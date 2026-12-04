using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Clips;

namespace TroubleCouple.Application.Clips;

/// <summary>Where uploaded clips live (D31): a folder in a Docker volume, and the largest file accepted.</summary>
public sealed class MediaOptions
{
    public const string SectionName = "Media";

    public string Root { get; set; } = "/data/media";

    public long MaxUploadBytes { get; set; } = 500L * 1024 * 1024;
}

/// <summary>Stores the files of uploaded clips; one file per clip, named after its id.</summary>
public interface IMediaStore
{
    Task SaveAsync(Guid clipId, Stream content, CancellationToken cancellationToken);

    void Delete(Guid clipId);

    /// <summary>Every uploaded clip, for Delete workspace (Phase 11).</summary>
    void DeleteAll();

    /// <summary>The file on disk, or null when it is missing.</summary>
    string? PathOf(Guid clipId);
}

/// <summary>Decision D31: an mp4 the team uploads becomes a Draft clip of kind "upload" in Content &amp; Clips.</summary>
public sealed class ClipUploadService(IAppDbContext db, IMediaStore media, IOptions<MediaOptions> options, TimeProvider clock)
{
    private const int MaxTitle = 200;

    /// <param name="open">Opens the uploaded file; called twice (check, then store), so it must start at the beginning each time.</param>
    public async Task<ClipDto> UploadAsync(Func<Stream> open, long length, string fileName, string? title, string uploaderName, CancellationToken cancellationToken)
    {
        var max = options.Value.MaxUploadBytes;
        if (length > max)
        {
            throw Invalid($"The file is larger than {Size(max)}.");
        }

        Mp4Info? info;
        await using (var check = open())
        {
            info = Mp4Info.Read(check);
        }

        if (info is null)
        {
            throw Invalid("Only mp4 files can be uploaded.");
        }

        var name = (string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(fileName) : title).Trim();
        var clip = Clip.FromUpload(name.Length == 0 ? "Uploaded clip" : name[..Math.Min(name.Length, MaxTitle)], uploaderName, info.DurationSec, clock.GetUtcNow());

        await using (var content = open())
        {
            await media.SaveAsync(clip.Id, content, cancellationToken);
        }

        try
        {
            db.Clips.Add(clip);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            media.Delete(clip.Id);
            throw;
        }

        return ClipService.ToDto(clip);
    }

    /// <summary>Removes an uploaded clip and its file. Twitch clips stay; the team archives those instead.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var clip = await db.Clips.SingleOrDefaultAsync(c => c.Id == id, cancellationToken) ?? throw new NotFoundException("Clip not found");
        if (clip.Kind != ClipKinds.Upload)
        {
            throw new ConflictException("Only uploaded clips can be removed. Archive a Twitch clip to hide it.");
        }

        db.Clips.Remove(clip);
        await db.SaveChangesAsync(cancellationToken);
        media.Delete(clip.Id);
    }

    private static string Size(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / (1024 * 1024)} MB" : $"{Math.Max(1, bytes / 1024)} KB";

    private static ValidationException Invalid(string message) => new(new Dictionary<string, string[]> { ["file"] = [message] });
}

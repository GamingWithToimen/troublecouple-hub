using Microsoft.Extensions.Options;
using TroubleCouple.Application.Clips;

namespace TroubleCouple.Infrastructure.Media;

/// <summary>Uploaded clips on disk (D31): <c>{Media:Root}/{clipId}.mp4</c>, written to a temp name first.</summary>
public sealed class FileMediaStore(IOptions<MediaOptions> options) : IMediaStore
{
    private string Root => options.Value.Root;

    public async Task SaveAsync(Guid clipId, Stream content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Root);
        var target = FileOf(clipId);
        var partial = target + ".part";
        await using (var file = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await content.CopyToAsync(file, cancellationToken);
        }

        File.Move(partial, target, overwrite: true);
    }

    public void Delete(Guid clipId)
    {
        if (File.Exists(FileOf(clipId)))
        {
            File.Delete(FileOf(clipId));
        }
    }

    public void DeleteAll()
    {
        if (!Directory.Exists(Root))
        {
            return;
        }

        // Files only: the folder may be a mounted volume (docker-compose.prod.yml) that cannot be removed itself.
        foreach (var file in Directory.EnumerateFiles(Root))
        {
            File.Delete(file);
        }
    }

    public string? PathOf(Guid clipId) => File.Exists(FileOf(clipId)) ? FileOf(clipId) : null;

    private string FileOf(Guid clipId) => Path.Combine(Root, $"{clipId:N}.mp4");
}

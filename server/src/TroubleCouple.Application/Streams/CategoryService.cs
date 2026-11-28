using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Streams;

public sealed record CategoryDto(Guid Id, string TwitchId, string Name, string BoxArtUrl);

/// <summary>The stream form's Category select: Twitch search, remembered locally, recent ones first (B8).</summary>
public sealed class CategoryService(IAppDbContext db, ITwitchApi twitch, IMemoryCache cache, TimeProvider clock)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(10);
    private const int RecentCount = 8;

    public async Task<IReadOnlyList<CategoryDto>> SearchAsync(string? query, CancellationToken cancellationToken)
    {
        var q = query?.Trim() ?? string.Empty;
        if (q.Length == 0)
        {
            return await db.Categories.AsNoTracking()
                .Where(c => c.LastUsedAt != null)
                .OrderByDescending(c => c.LastUsedAt)
                .Take(RecentCount)
                .Select(c => new CategoryDto(c.Id, c.TwitchCategoryId, c.Name, c.BoxArtUrl))
                .ToListAsync(cancellationToken);
        }

        var key = "categories:" + q.ToLowerInvariant();
        if (cache.TryGetValue(key, out IReadOnlyList<CategoryDto>? cached) && cached is not null)
        {
            return cached;
        }

        IReadOnlyList<TwitchCategory> found;
        try
        {
            found = await twitch.SearchCategoriesAsync(q, cancellationToken);
        }
        catch (Exception e) when (e is TwitchApiException or TwitchNotConnectedException)
        {
            // Twitch is down or disconnected: offer what the hub already knows instead of an empty list.
            var lower = q.ToLowerInvariant();
            return await db.Categories.AsNoTracking()
                .Where(c => c.Name.ToLower().Contains(lower))
                .OrderByDescending(c => c.LastUsedAt)
                .ThenBy(c => c.Name)
                .Take(20)
                .Select(c => new CategoryDto(c.Id, c.TwitchCategoryId, c.Name, c.BoxArtUrl))
                .ToListAsync(cancellationToken);
        }

        var result = await RememberAsync(found, cancellationToken);
        cache.Set(key, result, CacheFor);
        return result;
    }

    private async Task<IReadOnlyList<CategoryDto>> RememberAsync(IReadOnlyList<TwitchCategory> found, CancellationToken cancellationToken)
    {
        var ids = found.Select(f => f.Id).ToList();
        var known = await db.Categories.Where(c => ids.Contains(c.TwitchCategoryId)).ToDictionaryAsync(c => c.TwitchCategoryId, cancellationToken);
        var now = clock.GetUtcNow();
        var result = new List<CategoryDto>(found.Count);
        foreach (var f in found)
        {
            if (known.TryGetValue(f.Id, out var category))
            {
                category.Refresh(f.Name, f.BoxArtUrl, now);
            }
            else
            {
                category = Category.Create(f.Id, f.Name, f.BoxArtUrl, now);
                db.Categories.Add(category);
            }

            result.Add(new CategoryDto(category.Id, f.Id, f.Name, f.BoxArtUrl));
        }

        await db.SaveChangesAsync(cancellationToken);
        return result;
    }
}

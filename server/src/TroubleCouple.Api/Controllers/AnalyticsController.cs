using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Application.Analytics;
using TroubleCouple.Application.Authorization;

namespace TroubleCouple.Api.Controllers;

[ApiController]
[Route("api/analytics")]
[Authorize(Policy = Permissions.AnalyticsRead)]
public sealed class AnalyticsController(AnalyticsService analytics) : ControllerBase
{
    [HttpGet("summary")]
    public Task<SummaryDto> Summary([FromQuery] string? range, CancellationToken ct) => analytics.SummaryAsync(range, ct);

    [HttpGet("streams")]
    public Task<IReadOnlyList<StreamPointDto>> Streams([FromQuery] string? range, [FromQuery] int? last, CancellationToken ct) => analytics.StreamsAsync(range, last, ct);

    [HttpGet("retention")]
    public Task<RetentionDto> Retention(CancellationToken ct) => analytics.RetentionAsync(ct);

    [HttpGet("categories")]
    public Task<IReadOnlyList<CategoryRowDto>> Categories([FromQuery] string? range, CancellationToken ct) => analytics.CategoriesAsync(range, ct);

    [HttpGet("growth")]
    public Task<IReadOnlyList<GrowthPointDto>> Growth([FromQuery] int months = 12, CancellationToken ct = default) => analytics.GrowthAsync(months, ct);

    [HttpGet("best-streams")]
    public Task<IReadOnlyList<BestStreamDto>> Best([FromQuery] string? range, [FromQuery] int limit = 5, CancellationToken ct = default) => analytics.BestStreamsAsync(range, limit, ct);

    [HttpGet("audience-heatmap")]
    public Task<IReadOnlyList<HeatCellDto>> Heatmap([FromQuery] string? range, CancellationToken ct) => analytics.HeatmapAsync(range, ct);

    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] string? range, CancellationToken ct) =>
        File(Encoding.UTF8.GetBytes(await analytics.ExportCsvAsync(range, ct)), "text/csv", $"troublecouple-streams-{range ?? "30d"}.csv");
}

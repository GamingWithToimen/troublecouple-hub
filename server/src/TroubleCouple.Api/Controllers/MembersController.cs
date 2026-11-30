using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Community;

namespace TroubleCouple.Api.Controllers;

/// <summary>Members table, drawer, notes and export (api.md §8).</summary>
[ApiController]
[Route("api/members")]
[Authorize(Policy = Permissions.CommunityRead)]
public sealed class MembersController(MemberService members, MemberActionService actions) : ControllerBase
{
    [HttpGet]
    public Task<MemberPageDto> List([FromQuery] string? q, [FromQuery] string? role, [FromQuery] int page = 1, CancellationToken ct = default) =>
        members.ListAsync(q, role, page, ct);

    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] string? q, [FromQuery] string? role, CancellationToken ct) =>
        File(Encoding.UTF8.GetBytes(await members.ExportAsync(q, role, ct)), "text/csv", "members.csv");

    /// <summary>The link picker: Discord-only members (D7).</summary>
    [HttpGet("discord")]
    public Task<IReadOnlyList<DiscordPickDto>> DiscordOnly([FromQuery] string? q, CancellationToken ct) => actions.DiscordOnlyAsync(q, ct);

    [HttpGet("{id:guid}")]
    public Task<MemberDetailDto> Get(Guid id, CancellationToken ct) => members.GetAsync(id, ct);

    [HttpPost("{id:guid}/notes")]
    [Authorize(Policy = Permissions.CommunityWrite)]
    public async Task<IActionResult> AddNote(Guid id, NoteRequest request, CancellationToken ct)
    {
        var note = await members.AddNoteAsync(id, User.UserId(), request, ct);
        return Created($"/api/members/{id}", note);
    }

    [HttpPost("{id:guid}/vip")]
    [Authorize(Policy = Permissions.CommunityVip)]
    public Task<MemberActionResult> GiveVip(Guid id, CancellationToken ct) => actions.VipAsync(id, true, User.UserId(), ct);

    [HttpDelete("{id:guid}/vip")]
    [Authorize(Policy = Permissions.CommunityVip)]
    public Task<MemberActionResult> RemoveVip(Guid id, CancellationToken ct) => actions.VipAsync(id, false, User.UserId(), ct);

    [HttpPost("{id:guid}/timeout")]
    [Authorize(Policy = Permissions.CommunityWrite)]
    public Task<MemberActionResult> Timeout(Guid id, TimeoutRequest request, CancellationToken ct) => actions.TimeoutAsync(id, request, User.UserId(), ct);

    [HttpPost("{id:guid}/ban")]
    [Authorize(Policy = Permissions.CommunityBan)]
    public Task<MemberActionResult> Ban(Guid id, BanRequest request, CancellationToken ct) => actions.BanAsync(id, request, User.UserId(), ct);

    [HttpDelete("{id:guid}/ban")]
    [Authorize(Policy = Permissions.CommunityBan)]
    public Task<MemberActionResult> Unban(Guid id, CancellationToken ct) => actions.UnbanAsync(id, User.UserId(), ct);

    [HttpPost("{id:guid}/link")]
    [Authorize(Policy = Permissions.CommunityWrite)]
    public Task<MemberActionResult> Link(Guid id, LinkRequest request, CancellationToken ct) => actions.LinkAsync(id, request, ct);

    [HttpDelete("{id:guid}/link")]
    [Authorize(Policy = Permissions.CommunityWrite)]
    public Task<MemberActionResult> Unlink(Guid id, CancellationToken ct) => actions.UnlinkAsync(id, ct);
}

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
public sealed class MembersController(MemberService members) : ControllerBase
{
    [HttpGet]
    public Task<MemberPageDto> List([FromQuery] string? q, [FromQuery] string? role, [FromQuery] int page = 1, CancellationToken ct = default) =>
        members.ListAsync(q, role, page, ct);

    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] string? q, [FromQuery] string? role, CancellationToken ct) =>
        File(Encoding.UTF8.GetBytes(await members.ExportAsync(q, role, ct)), "text/csv", "members.csv");

    [HttpGet("{id:guid}")]
    public Task<MemberDetailDto> Get(Guid id, CancellationToken ct) => members.GetAsync(id, ct);

    [HttpPost("{id:guid}/notes")]
    [Authorize(Policy = Permissions.CommunityWrite)]
    public async Task<IActionResult> AddNote(Guid id, NoteRequest request, CancellationToken ct)
    {
        var note = await members.AddNoteAsync(id, User.UserId(), request, ct);
        return Created($"/api/members/{id}", note);
    }
}

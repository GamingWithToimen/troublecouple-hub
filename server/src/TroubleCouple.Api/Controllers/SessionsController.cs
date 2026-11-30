using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Sessions;

namespace TroubleCouple.Api.Controllers;

/// <summary>Gaming sessions (api.md §10). Everyone signed in may see and join; planning needs the sessions area.</summary>
[ApiController]
[Route("api/sessions")]
[Authorize]
public sealed class SessionsController(SessionService sessions) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<SessionCardDto>> List([FromQuery] string? tab, CancellationToken ct) => sessions.ListAsync(tab, User.UserId(), ct);

    [HttpGet("{id:guid}")]
    public async Task<SessionDetailDto> Get(Guid id, CancellationToken ct) => WithEtag(await sessions.GetAsync(id, User.UserId(), ct));

    [HttpPost]
    [Authorize(Policy = Permissions.SessionsWrite)]
    public async Task<IActionResult> Create(SessionRequest request, CancellationToken ct)
    {
        var s = WithEtag(await sessions.CreateAsync(request, User.UserId(), ct));
        return Created($"/api/sessions/{s.Id}", s);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.SessionsWrite)]
    public async Task<SessionDetailDto> Update(Guid id, SessionRequest request, CancellationToken ct) =>
        WithEtag(await sessions.UpdateAsync(id, request, Request.Headers.IfMatch.FirstOrDefault(), User.UserId(), ct));

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = Permissions.SessionsWrite)]
    public async Task<SessionDetailDto> Cancel(Guid id, CancellationToken ct) => WithEtag(await sessions.CancelAsync(id, User.UserId(), ct));

    [HttpPost("{id:guid}/join")]
    public Task<SessionJoinDto> Join(Guid id, CancellationToken ct) => sessions.JoinAsync(id, User.UserId(), ct);

    [HttpDelete("{id:guid}/join")]
    public Task<SessionJoinDto> Leave(Guid id, CancellationToken ct) => sessions.LeaveAsync(id, User.UserId(), ct);

    [HttpPut("{id:guid}/result")]
    [Authorize(Policy = Permissions.SessionsWrite)]
    public async Task<SessionDetailDto> Result(Guid id, SessionResultRequest request, CancellationToken ct) => WithEtag(await sessions.SetResultAsync(id, request, User.UserId(), ct));

    private SessionDetailDto WithEtag(SessionDetailDto session)
    {
        Response.Headers[HeaderNames.ETag] = $"\"{session.Etag}\"";
        return session;
    }
}

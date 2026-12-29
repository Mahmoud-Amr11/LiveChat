
using LiveChat.Api.Hubs;
using LiveChat.Application.Authentication;
using LiveChat.Application.ChatSessions.DTOs;
using LiveChat.Application.ChatSessions.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace LiveChat.Api.Controllers
{
    [ApiController]
    [Route("api/chat-sessions")]
    public class ChatSessionsController : ControllerBase
    {
        private readonly IChatSessionService _chatSessionService;
        private readonly IHubContext<ChatHub> _hubContext;

        public ChatSessionsController(
            IChatSessionService chatSessionService,
            IHubContext<ChatHub> hubContext)
        {
            _chatSessionService = chatSessionService;
            _hubContext = hubContext;
        }

        [HttpPost]
        [Authorize(Roles = AppRoles.User)]
        public async Task<ActionResult<ChatSessionResponse>> Open(
            CancellationToken cancellationToken)
        {
            var userId = GetCurrentUserId();

            if (userId is null)
                return Unauthorized();

            var session = await _chatSessionService.OpenForUserAsync(
                userId.Value,
                cancellationToken);

            // Notify connected Admins about the new/open conversation.
            await _hubContext.Clients
                .Group(ChatHub.AdminsGroupName)
                .SendAsync(
                    "ChatSessionCreated",
                    session,
                    cancellationToken);

            return Ok(session);
        }

        [HttpGet("me")]
        [Authorize(Roles = AppRoles.User)]
        public async Task<ActionResult<ChatSessionResponse>> GetMine(
            CancellationToken cancellationToken)
        {
            var userId = GetCurrentUserId();

            if (userId is null)
                return Unauthorized();

            var session = await _chatSessionService.GetCurrentForUserAsync(
                userId.Value,
                cancellationToken);

            if (session is null)
                return NoContent();

            return Ok(session);
        }

        [HttpGet]
        [Authorize(Roles = AppRoles.Admin)]
        public async Task<ActionResult<IReadOnlyCollection<ChatSessionResponse>>>
            GetOpenSessions(
                CancellationToken cancellationToken)
        {
            var sessions =
                await _chatSessionService.GetOpenSessionsForAdminAsync(
                    cancellationToken);

            return Ok(sessions);
        }

        [HttpPut("{id:guid}/assign")]
        [Authorize(Roles = AppRoles.Admin)]
        public async Task<ActionResult<ChatSessionResponse>> Assign(
            Guid id,
            CancellationToken cancellationToken)
        {
            var adminId = GetCurrentUserId();

            if (adminId is null)
                return Unauthorized();

            try
            {
                var session =
                    await _chatSessionService.AssignToAdminAsync(
                        id,
                        adminId.Value,
                        cancellationToken);

                if (session is null)
                {
                    return NotFound(new
                    {
                        Errors = new[]
                        {
                            "Chat session was not found."
                        }
                    });
                }

                // Notify the User currently connected to this session.
                await _hubContext.Clients
                    .Group(ChatHub.GetSessionGroupName(id))
                    .SendAsync(
                        "ChatSessionUpdated",
                        session,
                        cancellationToken);

                // Notify all connected Admin dashboards.
                await _hubContext.Clients
                    .Group(ChatHub.AdminsGroupName)
                    .SendAsync(
                        "ChatSessionUpdated",
                        session,
                        cancellationToken);

                return Ok(session);
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new
                {
                    Errors = new[] { ex.Message }
                });
            }
        }

        private Guid? GetCurrentUserId()
        {
            var subject = User.FindFirstValue(
                JwtRegisteredClaimNames.Sub);

            return Guid.TryParse(subject, out var userId)
                ? userId
                : null;
        }
    }
}

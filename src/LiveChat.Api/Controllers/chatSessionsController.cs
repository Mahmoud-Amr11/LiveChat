using LiveChat.Application.Authentication;
using LiveChat.Application.ChatSessions.DTOs;
using LiveChat.Application.ChatSessions.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace LiveChat.Api.Controllers
{
    [ApiController]
    [Route("api/chat-sessions")]
    public class ChatSessionsController : ControllerBase
    {
        private readonly IChatSessionService _chatSessionService;

        public ChatSessionsController(
            IChatSessionService chatSessionService)
        {
            _chatSessionService = chatSessionService;
        }

        [HttpPost]
        [Authorize(Roles = AppRoles.User)]
        [ProducesResponseType(
            typeof(ChatSessionResponse),
            StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<ActionResult<ChatSessionResponse>> Open(
            CancellationToken cancellationToken)
        {
            var userId = GetCurrentUserId();

            if (userId is null)
                return Unauthorized();

            var session = await _chatSessionService.OpenForUserAsync(
                userId.Value,
                cancellationToken);

            return Ok(session);
        }

        [HttpGet("me")]
        [Authorize(Roles = AppRoles.User)]
        [ProducesResponseType(
            typeof(ChatSessionResponse),
            StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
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
        [ProducesResponseType(
            typeof(IReadOnlyCollection<ChatSessionResponse>),
            StatusCodes.Status200OK)]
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
        [ProducesResponseType(
            typeof(ChatSessionResponse),
            StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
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

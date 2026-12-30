using LiveChat.Api.Hubs;
using LiveChat.Application.Authentication;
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
    [Authorize(Roles = AppRoles.Admin)]
    public class ChatSessionActionsController : ControllerBase
    {
        private readonly IChatSessionClosureService _closureService;
        private readonly IHubContext<ChatHub> _hubContext;

        public ChatSessionActionsController(
            IChatSessionClosureService closureService,
            IHubContext<ChatHub> hubContext)
        {
            _closureService = closureService;
            _hubContext = hubContext;
        }

        [HttpPut("{id:guid}/close")]
        public async Task<ActionResult> Close(
            Guid id,
            CancellationToken cancellationToken)
        {
            var subject = User.FindFirstValue(
                JwtRegisteredClaimNames.Sub);

            if (!Guid.TryParse(subject, out var adminId))
            {
                return Unauthorized();
            }

            try
            {
                var session = await _closureService.CloseByAdminAsync(
                    id,
                    adminId,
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


                await _hubContext.Clients
                    .Group(ChatHub.GetSessionGroupName(id))
                    .SendAsync(
                        "ChatSessionUpdated",
                        session,
                        cancellationToken);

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
    }
}

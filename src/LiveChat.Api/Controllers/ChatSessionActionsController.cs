using LiveChat.Api.Hubs;
using LiveChat.Application.Authentication;
using LiveChat.Application.ChatSessions.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using System.Security.Claims;

namespace LiveChat.Api.Controllers
{
    [ApiController]
    [Route("api/chat-sessions")]
    [Authorize]
    public class ChatSessionActionsController : ControllerBase
    {
        private readonly IChatSessionLifecycleService _lifecycleService;
        private readonly IHubContext<ChatHub> _hubContext;

        public ChatSessionActionsController(
            IChatSessionLifecycleService lifecycleService,
            IHubContext<ChatHub> hubContext)
        {
            _lifecycleService = lifecycleService;
            _hubContext = hubContext;
        }

        [HttpPut("{id:guid}/close")]
        [Authorize(Roles = AppRoles.Admin)]
        public async Task<IActionResult> CloseSession(
            Guid id,
            CancellationToken cancellationToken)
        {
            var adminIdValue =
                User.FindFirstValue("sub") ??
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(adminIdValue, out var adminId))
            {
                return Unauthorized();
            }

            var session = await _lifecycleService.CloseByAdminAsync(
                id,
                adminId,
                cancellationToken);

            if (session is null)
            {
                return NotFound();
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
    }
}
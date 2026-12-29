using LiveChat.Application.Authentication;
using LiveChat.Application.ChatMessages.DTOs;
using LiveChat.Application.ChatMessages.Interfaces;
using LiveChat.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace LiveChat.Api.Controllers
{
    [ApiController]
    [Route("api/chat-sessions/{chatSessionId:guid}/messages")]
    [Authorize]
    public class ChatMessagesController : ControllerBase
    {
        private readonly IChatMessageService _messageService;

        public ChatMessagesController(
            IChatMessageService messageService)
        {
            _messageService = messageService;
        }

        [HttpPost]
        [ProducesResponseType(
            typeof(ChatMessageResponse),
            StatusCodes.Status201Created)]
        public async Task<ActionResult<ChatMessageResponse>> Send(
            Guid chatSessionId,
            [FromBody] SendTextMessageRequest request,
            CancellationToken cancellationToken)
        {
            if (!TryGetCurrentSender(
                out var senderId,
                out var senderType))
            {
                return Forbid();
            }

            try
            {
                var message =
                    await _messageService.SendTextMessageAsync(
                        chatSessionId,
                        senderId,
                        senderType,
                        request.Content,
                        cancellationToken);

                return StatusCode(
                    StatusCodes.Status201Created,
                    message);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new
                {
                    Errors = new[] { ex.Message }
                });
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new
                {
                    Errors = new[] { ex.Message }
                });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new
                {
                    Errors = new[] { ex.Message }
                });
            }
        }

        [HttpGet]
        [ProducesResponseType(
            typeof(IReadOnlyCollection<ChatMessageResponse>),
            StatusCodes.Status200OK)]
        public async Task<ActionResult<IReadOnlyCollection<ChatMessageResponse>>>
            GetMessages(
                Guid chatSessionId,
                [FromQuery] int page = 1,
                [FromQuery] int pageSize = 50,
                CancellationToken cancellationToken = default)
        {
            if (!TryGetCurrentSender(
                out var requesterId,
                out var requesterType))
            {
                return Forbid();
            }

            try
            {
                var messages =
                    await _messageService.GetMessagesAsync(
                        chatSessionId,
                        requesterId,
                        requesterType,
                        page,
                        pageSize,
                        cancellationToken);

                return Ok(messages);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new
                {
                    Errors = new[] { ex.Message }
                });
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new
                {
                    Errors = new[] { ex.Message }
                });
            }
        }

        private bool TryGetCurrentSender(
            out Guid senderId,
            out SenderType senderType)
        {
            senderId = Guid.Empty;
            senderType = default;

            var subject = User.FindFirstValue(
                JwtRegisteredClaimNames.Sub);

            if (!Guid.TryParse(subject, out senderId))
            {
                return false;
            }

            if (User.IsInRole(AppRoles.Admin))
            {
                senderType = SenderType.Admin;
                return true;
            }

            if (User.IsInRole(AppRoles.User))
            {
                senderType = SenderType.User;
                return true;
            }

            return false;
        }
    }
}

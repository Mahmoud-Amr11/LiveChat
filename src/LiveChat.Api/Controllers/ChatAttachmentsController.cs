using LiveChat.Api.Hubs;
using LiveChat.Application.Authentication;
using LiveChat.Application.ChatMessages.Interfaces;
using LiveChat.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using System.Security.Claims;

namespace LiveChat.Api.Controllers
{
    [ApiController]
    [Route("api")]
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.User)]
    public sealed class ChatAttachmentsController : ControllerBase
    {
        private const long MaxRequestSize = 11 * 1024 * 1024;

        private readonly IChatAttachmentService _attachmentService;
        private readonly IHubContext<ChatHub> _hubContext;

        public ChatAttachmentsController(
            IChatAttachmentService attachmentService,
            IHubContext<ChatHub> hubContext)
        {
            _attachmentService = attachmentService;
            _hubContext = hubContext;
        }

        [HttpPost("chat-sessions/{chatSessionId:guid}/attachments")]
        [RequestSizeLimit(MaxRequestSize)]
        [RequestFormLimits(
            MultipartBodyLengthLimit = MaxRequestSize)]
        public async Task<IActionResult> Upload(
            Guid chatSessionId,
            [FromForm] IFormFile? file,
            [FromForm] AttachmentType attachmentType,
            [FromForm] int? durationSeconds,
            CancellationToken cancellationToken)
        {
            if (file is null || file.Length == 0)
            {
                return BadRequest("A file is required.");
            }

            if (!TryGetRequester(
                out var requesterId,
                out var senderType))
            {
                return Unauthorized();
            }

            await using var fileStream = file.OpenReadStream();

            var attachment = await _attachmentService.UploadAsync(
                chatSessionId,
                requesterId,
                senderType,
                fileStream,
                file.FileName,
                file.ContentType,
                attachmentType,
                durationSeconds,
                cancellationToken);

            await _hubContext.Clients
                .Group(ChatHub.GetSessionGroupName(chatSessionId))
                .SendAsync(
                    "AttachmentUploaded",
                    new
                    {
                        ChatSessionId = chatSessionId,
                        Attachment = attachment
                    },
                    cancellationToken);

            return Ok(attachment);
        }

        [HttpGet("chat-attachments/{attachmentId:guid}")]
        public async Task<IActionResult> Download(
            Guid attachmentId,
            CancellationToken cancellationToken)
        {
            if (!TryGetRequester(
                out var requesterId,
                out var requesterType))
            {
                return Unauthorized();
            }

            var attachment = await _attachmentService.DownloadAsync(
                attachmentId,
                requesterId,
                requesterType,
                cancellationToken);

            if (attachment is null)
            {
                return NotFound();
            }

            return File(
                attachment.Value.Content,
                attachment.Value.ContentType,
                attachment.Value.FileName);
        }

        private bool TryGetRequester(
            out Guid requesterId,
            out SenderType senderType)
        {
            requesterId = Guid.Empty;
            senderType = default;

            var userId =
                User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                User.FindFirstValue("sub");

            if (!Guid.TryParse(userId, out requesterId))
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
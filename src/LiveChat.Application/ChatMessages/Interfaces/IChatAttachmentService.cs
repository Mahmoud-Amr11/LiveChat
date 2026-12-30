using LiveChat.Application.ChatMessages.DTOs;
using LiveChat.Domain.Enums;

namespace LiveChat.Application.ChatMessages.Interfaces
{
    public interface IChatAttachmentService
    {
        Task<ChatAttachmentResponse> UploadAsync(
            Guid chatSessionId,
            Guid senderId,
            SenderType senderType,
            Stream fileStream,
            string originalFileName,
            string contentType,
            AttachmentType attachmentType,
            int? durationSeconds = null,
            CancellationToken cancellationToken = default);

        Task<(
            Stream Content,
            string FileName,
            string ContentType,
            long SizeInBytes
        )?> DownloadAsync(
            Guid attachmentId,
            Guid requesterId,
            SenderType requesterType,
            CancellationToken cancellationToken = default);
    }
}
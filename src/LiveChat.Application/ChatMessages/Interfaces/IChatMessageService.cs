using LiveChat.Application.ChatMessages.DTOs;
using LiveChat.Domain.Enums;

namespace LiveChat.Application.ChatMessages.Interfaces
{
    public interface IChatMessageService
    {
        Task<ChatMessageResponse> SendTextMessageAsync(
            Guid chatSessionId,
            Guid senderId,
            SenderType senderType,
            string content,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyCollection<ChatMessageResponse>> GetMessagesAsync(
            Guid chatSessionId,
            Guid requesterId,
            SenderType requesterType,
            int page,
            int pageSize,
            CancellationToken cancellationToken = default);

        Task<MessagesSeenResponse> MarkMessagesSeenAsync(
            Guid chatSessionId,
            Guid requesterId,
            SenderType requesterType,
            IReadOnlyCollection<Guid> messageIds,
            CancellationToken cancellationToken = default);
    }
}

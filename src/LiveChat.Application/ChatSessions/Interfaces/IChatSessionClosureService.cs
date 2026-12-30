using LiveChat.Application.ChatSessions.DTOs;

namespace LiveChat.Application.ChatSessions.Interfaces
{
    public interface IChatSessionClosureService
    {
        Task<ChatSessionResponse?> CloseByAdminAsync(
            Guid chatSessionId,
            Guid adminId,
            CancellationToken cancellationToken = default);
    }
}

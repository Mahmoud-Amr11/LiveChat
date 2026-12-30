
using LiveChat.Application.ChatSessions.DTOs;

namespace LiveChat.Application.ChatSessions.Interfaces
{
    public interface IChatSessionLifecycleService
    {
        Task<ChatSessionResponse?> CloseByAdminAsync(
            Guid chatSessionId,
            Guid adminId,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyCollection<ChatSessionLifecycleEvent>>
            ProcessDueSessionsAsync(
                CancellationToken cancellationToken = default);
    }
}

using LiveChat.Application.ChatSessions.DTOs;

namespace LiveChat.Application.ChatSessions.Interfaces
{
    public interface IChatSessionService
    {
        Task<ChatSessionResponse> OpenForUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default);

        Task<ChatSessionResponse?> GetCurrentForUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyCollection<ChatSessionResponse>>
            GetOpenSessionsForAdminAsync(
                CancellationToken cancellationToken = default);

        Task<ChatSessionResponse?> AssignToAdminAsync(
            Guid chatSessionId,
            Guid adminId,
            CancellationToken cancellationToken = default);
    }
}

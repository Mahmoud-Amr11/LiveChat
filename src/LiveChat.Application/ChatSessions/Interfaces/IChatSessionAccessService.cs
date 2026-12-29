namespace LiveChat.Application.ChatSessions.Interfaces
{
    public interface IChatSessionAccessService
    {
        Task<bool> CanAccessAsync(
            Guid sessionId,
            Guid userId,
            bool isAdmin,
            CancellationToken cancellationToken = default);
    }
}



using LiveChat.Application.ChatSessions.Interfaces;
using LiveChat.Domain.Enums;
using LiveChat.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace LiveChat.Infrastructure.Services
{
    public class ChatSessionAccessService : IChatSessionAccessService
    {
        private readonly ApplicationDbContext _dbContext;

        public ChatSessionAccessService(
            ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<bool> CanAccessAsync(
            Guid sessionId,
            Guid userId,
            bool isAdmin,
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;

            var session = await _dbContext.ChatSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == sessionId,
                    cancellationToken);

            if (session is null)
                return false;

            if (session.ExpiresAt <= now)
                return false;

            if (session.Status != ChatStatus.WaitingForAdmin &&
                session.Status != ChatStatus.Active)
            {
                return false;
            }

            if (isAdmin)
            {
                return session.AssignedAdminId == userId &&
                       session.Status == ChatStatus.Active;
            }

            return session.UserId == userId;
        }
    }
}

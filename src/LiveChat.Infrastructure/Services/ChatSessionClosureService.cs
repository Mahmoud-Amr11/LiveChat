
using LiveChat.Application.Authentication;
using LiveChat.Application.ChatSessions.DTOs;
using LiveChat.Application.ChatSessions.Interfaces;
using LiveChat.Domain.Enums;
using LiveChat.Infrastructure.Identity;
using LiveChat.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LiveChat.Infrastructure.Services
{
    public sealed class ChatSessionClosureService
        : IChatSessionClosureService
    {
        private readonly ApplicationDbContext _dbContext;
        private readonly UserManager<ApplicationUser> _userManager;

        public ChatSessionClosureService(
            ApplicationDbContext dbContext,
            UserManager<ApplicationUser> userManager)
        {
            _dbContext = dbContext;
            _userManager = userManager;
        }

        public async Task<ChatSessionResponse?> CloseByAdminAsync(
            Guid chatSessionId,
            Guid adminId,
            CancellationToken cancellationToken = default)
        {
            var admin = await _userManager.FindByIdAsync(
                adminId.ToString());

            if (admin is null ||
                !await _userManager.IsInRoleAsync(
                    admin,
                    AppRoles.Admin))
            {
                throw new UnauthorizedAccessException(
                    "The current account is not an Admin.");
            }

            var session = await _dbContext.ChatSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == chatSessionId,
                    cancellationToken);

            if (session is null)
            {
                return null;
            }

            if (session.AssignedAdminId != adminId)
            {
                throw new UnauthorizedAccessException(
                    "You are not assigned to this chat session.");
            }


            if (session.Status == ChatStatus.Closed ||
                session.Status == ChatStatus.Expired)
            {
                return await GetResponseAsync(
                    chatSessionId,
                    cancellationToken);
            }

            if (session.Status != ChatStatus.Active)
            {
                throw new InvalidOperationException(
                    "Only an active chat session can be closed.");
            }

            var now = DateTime.UtcNow;


            if (session.ExpiresAt <= now)
            {
                await ExpireSessionAsync(
                    chatSessionId,
                    now,
                    cancellationToken);

                return await GetResponseAsync(
                    chatSessionId,
                    cancellationToken);
            }

            var affectedRows = await _dbContext.ChatSessions
                .Where(x =>
                    x.Id == chatSessionId &&
                    x.AssignedAdminId == adminId &&
                    x.Status == ChatStatus.Active &&
                    x.ExpiresAt > now)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            x => x.Status,
                            ChatStatus.Closed)
                        .SetProperty(
                            x => x.CloseReason,
                            (ChatCloseReason?)ChatCloseReason.AdminClosed)
                        .SetProperty(
                            x => x.ClosedAt,
                            (DateTime?)now)
                        .SetProperty(
                            x => x.LastActivityAt,
                            now),
                    cancellationToken);

            if (affectedRows == 0)
            {
                var latest = await _dbContext.ChatSessions
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == chatSessionId,
                        cancellationToken);

                if (latest is null)
                {
                    return null;
                }

                if (latest.AssignedAdminId != adminId)
                {
                    throw new UnauthorizedAccessException(
                        "You are not assigned to this chat session.");
                }

                if (latest.Status == ChatStatus.Closed ||
                    latest.Status == ChatStatus.Expired)
                {
                    return await GetResponseAsync(
                        chatSessionId,
                        cancellationToken);
                }

                if (latest.ExpiresAt <= DateTime.UtcNow)
                {
                    await ExpireSessionAsync(
                        chatSessionId,
                        DateTime.UtcNow,
                        cancellationToken);

                    return await GetResponseAsync(
                        chatSessionId,
                        cancellationToken);
                }

                throw new InvalidOperationException(
                    "The chat session could not be closed. Refresh and try again.");
            }

            return await GetResponseAsync(
                chatSessionId,
                cancellationToken);
        }

        private async Task ExpireSessionAsync(
            Guid sessionId,
            DateTime now,
            CancellationToken cancellationToken)
        {
            await _dbContext.ChatSessions
                .Where(x =>
                    x.Id == sessionId &&
                    (x.Status == ChatStatus.WaitingForAdmin ||
                     x.Status == ChatStatus.Active) &&
                    x.ExpiresAt <= now)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            x => x.Status,
                            ChatStatus.Expired)
                        .SetProperty(
                            x => x.CloseReason,
                            (ChatCloseReason?)ChatCloseReason.MaxDurationReached)
                        .SetProperty(
                            x => x.ClosedAt,
                            (DateTime?)now)
                        .SetProperty(
                            x => x.LastActivityAt,
                            now),
                    cancellationToken);
        }

        private async Task<ChatSessionResponse> GetResponseAsync(
            Guid sessionId,
            CancellationToken cancellationToken)
        {
            var response = await (
                from session in _dbContext.ChatSessions.AsNoTracking()

                join user in _dbContext.Users.AsNoTracking()
                    on session.UserId equals user.Id

                join assignedAdmin in _dbContext.Users.AsNoTracking()
                    on session.AssignedAdminId equals (Guid?)assignedAdmin.Id
                    into admins

                from admin in admins.DefaultIfEmpty()

                where session.Id == sessionId

                select new ChatSessionResponse
                {
                    Id = session.Id,
                    UserId = session.UserId,

                    UserDisplayName = user.DisplayName,
                    UserEmail = user.Email ?? string.Empty,

                    AssignedAdminId = session.AssignedAdminId,
                    AssignedAdminDisplayName =
                        admin == null ? null : admin.DisplayName,

                    Status = session.Status.ToString(),

                    CreatedAtUtc = session.CreatedAt,
                    LastActivityAtUtc = session.LastActivityAt,
                    ExpiresAtUtc = session.ExpiresAt,

                    ClosedAtUtc = session.ClosedAt,
                    CloseReason = session.CloseReason.HasValue
                        ? session.CloseReason.Value.ToString()
                        : null,

                    LastAdminMessageAtUtc =
                        session.LastAdminMessageAt,

                    LastUserMessageAtUtc =
                        session.LastUserMessageAt
                }
            ).SingleOrDefaultAsync(cancellationToken);

            return response ?? throw new InvalidOperationException(
                "Chat session could not be loaded.");
        }
    }
}

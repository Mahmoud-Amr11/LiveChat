
using LiveChat.Application.Authentication;
using LiveChat.Application.ChatSessions.DTOs;
using LiveChat.Application.ChatSessions.Interfaces;
using LiveChat.Domain.Entities;
using LiveChat.Domain.Enums;
using LiveChat.Infrastructure.Identity;
using LiveChat.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace LiveChat.Infrastructure.Services
{
    public class ChatSessionService : IChatSessionService
    {
        private readonly ApplicationDbContext _dbContext;
        private readonly UserManager<ApplicationUser> _userManager;

        public ChatSessionService(
            ApplicationDbContext dbContext,
            UserManager<ApplicationUser> userManager)
        {
            _dbContext = dbContext;
            _userManager = userManager;
        }


        public async Task<ChatSessionResponse> OpenForUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                await using var transaction =
                    await _dbContext.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var userExists = await _dbContext.Users
                    .AnyAsync(
                        x => x.Id == userId,
                        cancellationToken);

                if (!userExists)
                {
                    throw new InvalidOperationException(
                        "The authenticated user was not found.");
                }

                var now = DateTime.UtcNow;


                await ExpireUserSessionsAsync(
                    userId,
                    now,
                    cancellationToken);


                var existingSession = await _dbContext.ChatSessions
                    .Where(x =>
                        x.UserId == userId &&
                        (x.Status == ChatStatus.WaitingForAdmin ||
                         x.Status == ChatStatus.Active) &&
                        x.ExpiresAt > now)
                    .OrderByDescending(x => x.CreatedAt)
                    .FirstOrDefaultAsync(cancellationToken);

                if (existingSession is not null)
                {
                    var existingResponse =
                        await GetResponseAsync(
                            existingSession.Id,
                            cancellationToken);

                    await transaction.CommitAsync(cancellationToken);

                    return existingResponse;
                }


                var settings = await _dbContext.ChatSettings
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        x => x.Id == 1,
                        cancellationToken);

                if (settings is null)
                {
                    throw new InvalidOperationException(
                        "Chat settings were not found. Apply the database migration first.");
                }

                var session = new ChatSession
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    AssignedAdminId = null,
                    Status = ChatStatus.WaitingForAdmin,
                    CreatedAt = now,
                    LastActivityAt = now,
                    ExpiresAt = now.AddMinutes(
                        settings.MaxUserChatDurationMinutes)
                };

                await _dbContext.ChatSessions.AddAsync(
                    session,
                    cancellationToken);

                await _dbContext.SaveChangesAsync(cancellationToken);

                var response = await GetResponseAsync(
                    session.Id,
                    cancellationToken);

                await transaction.CommitAsync(cancellationToken);

                return response;
            }
            catch (DbUpdateException)
            {

                _dbContext.ChangeTracker.Clear();

                var now = DateTime.UtcNow;

                var existingSession = await _dbContext.ChatSessions
                    .AsNoTracking()
                    .Where(x =>
                        x.UserId == userId &&
                        (x.Status == ChatStatus.WaitingForAdmin ||
                         x.Status == ChatStatus.Active) &&
                        x.ExpiresAt > now)
                    .OrderByDescending(x => x.CreatedAt)
                    .FirstOrDefaultAsync(cancellationToken);

                if (existingSession is null)
                {
                    throw;
                }

                return await GetResponseAsync(
                    existingSession.Id,
                    cancellationToken);
            }
        }


        public async Task<ChatSessionResponse?> GetCurrentForUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;

            await ExpireUserSessionsAsync(
                userId,
                now,
                cancellationToken);

            var session = await _dbContext.ChatSessions
                .AsNoTracking()
                .Where(x =>
                    x.UserId == userId &&
                    (x.Status == ChatStatus.WaitingForAdmin ||
                     x.Status == ChatStatus.Active) &&
                    x.ExpiresAt > now)
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (session is null)
            {
                return null;
            }

            return await GetResponseAsync(
                session.Id,
                cancellationToken);
        }


        public async Task<IReadOnlyCollection<ChatSessionResponse>>
            GetOpenSessionsForAdminAsync(
                CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;

            var rows = await (
                from session in _dbContext.ChatSessions.AsNoTracking()

                join user in _dbContext.Users.AsNoTracking()
                    on session.UserId equals user.Id

                join assignedAdmin in _dbContext.Users.AsNoTracking()
                    on session.AssignedAdminId equals (Guid?)assignedAdmin.Id
                    into admins

                from admin in admins.DefaultIfEmpty()

                where
                    (session.Status == ChatStatus.WaitingForAdmin ||
                     session.Status == ChatStatus.Active) &&
                    session.ExpiresAt > now

                orderby session.CreatedAt

                select new
                {
                    Session = session,
                    UserDisplayName = user.DisplayName,
                    UserEmail = user.Email,
                    AdminDisplayName =
                        admin == null ? null : admin.DisplayName
                }
            ).ToListAsync(cancellationToken);

            return rows.Select(x => new ChatSessionResponse
            {
                Id = x.Session.Id,
                UserId = x.Session.UserId,
                UserDisplayName = x.UserDisplayName,
                UserEmail = x.UserEmail ?? string.Empty,

                AssignedAdminId = x.Session.AssignedAdminId,
                AssignedAdminDisplayName = x.AdminDisplayName,

                Status = x.Session.Status.ToString(),

                CreatedAtUtc = x.Session.CreatedAt,
                LastActivityAtUtc = x.Session.LastActivityAt,
                ExpiresAtUtc = x.Session.ExpiresAt,

                ClosedAtUtc = x.Session.ClosedAt,
                CloseReason = x.Session.CloseReason?.ToString(),

                LastAdminMessageAtUtc =
                    x.Session.LastAdminMessageAt,

                LastUserMessageAtUtc =
                    x.Session.LastUserMessageAt
            }).ToArray();
        }


        public async Task<ChatSessionResponse?> AssignToAdminAsync(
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

            var now = DateTime.UtcNow;

            var session = await _dbContext.ChatSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == chatSessionId,
                    cancellationToken);

            if (session is null)
            {
                return null;
            }


            if (session.ExpiresAt <= now &&
                (session.Status == ChatStatus.WaitingForAdmin ||
                 session.Status == ChatStatus.Active))
            {
                await ExpireSessionAsync(
                    chatSessionId,
                    now,
                    cancellationToken);

                throw new InvalidOperationException(
                    "This chat session has expired.");
            }

            if (session.Status != ChatStatus.WaitingForAdmin &&
                session.Status != ChatStatus.Active)
            {
                throw new InvalidOperationException(
                    "This chat session is no longer open.");
            }

            if (session.AssignedAdminId.HasValue &&
                session.AssignedAdminId.Value != adminId)
            {
                throw new InvalidOperationException(
                    "This chat session is already assigned to another Admin.");
            }


            var affectedRows = await _dbContext.ChatSessions
                .Where(x =>
                    x.Id == chatSessionId &&
                    x.ExpiresAt > now &&
                    (x.Status == ChatStatus.WaitingForAdmin ||
                     x.Status == ChatStatus.Active) &&
                    (x.AssignedAdminId == null ||
                     x.AssignedAdminId == adminId))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            x => x.AssignedAdminId,
                            (Guid?)adminId)
                        .SetProperty(
                            x => x.Status,
                            ChatStatus.Active)
                        .SetProperty(
                            x => x.LastActivityAt,
                            now),
                    cancellationToken);

            if (affectedRows == 0)
            {

                var latestSession = await _dbContext.ChatSessions
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == chatSessionId,
                        cancellationToken);

                if (latestSession is null)
                {
                    return null;
                }

                if (latestSession.AssignedAdminId.HasValue &&
                    latestSession.AssignedAdminId.Value != adminId)
                {
                    throw new InvalidOperationException(
                        "This chat session is already assigned to another Admin.");
                }

                throw new InvalidOperationException(
                    "The chat session could not be assigned. Refresh and try again.");
            }

            return await GetResponseAsync(
                chatSessionId,
                cancellationToken);
        }

        private async Task ExpireUserSessionsAsync(
            Guid userId,
            DateTime now,
            CancellationToken cancellationToken)
        {
            await _dbContext.ChatSessions
                .Where(x =>
                    x.UserId == userId &&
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
            var result = await (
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

            return result ?? throw new InvalidOperationException(
                "Chat session could not be loaded.");
        }
    }
}

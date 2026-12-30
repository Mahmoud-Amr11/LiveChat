
using LiveChat.Application.Authentication;
using LiveChat.Application.ChatMessages.DTOs;
using LiveChat.Application.ChatSessions.DTOs;
using LiveChat.Application.ChatSessions.Interfaces;
using LiveChat.Domain.Entities;
using LiveChat.Domain.Enums;
using LiveChat.Infrastructure.Identity;
using LiveChat.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LiveChat.Infrastructure.Services
{
    public sealed class ChatSessionLifecycleService
        : IChatSessionLifecycleService
    {
        private const int NoResponseTimeoutMinutes = 1;
        private const int ProcessingBatchSize = 100;

        private const string NoResponseMessage =
            "The chat will be terminated because we have not received a response from you.";

        private readonly ApplicationDbContext _dbContext;
        private readonly UserManager<ApplicationUser> _userManager;

        public ChatSessionLifecycleService(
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
                return await GetSessionResponseAsync(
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
                await TryExpireSessionAsync(
                    chatSessionId,
                    now,
                    cancellationToken);

                return await GetSessionResponseAsync(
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
                var latestSession = await _dbContext.ChatSessions
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == chatSessionId,
                        cancellationToken);

                if (latestSession is null)
                {
                    return null;
                }

                if (latestSession.AssignedAdminId != adminId)
                {
                    throw new UnauthorizedAccessException(
                        "You are not assigned to this chat session.");
                }

                if (latestSession.Status == ChatStatus.Closed ||
                    latestSession.Status == ChatStatus.Expired)
                {
                    return await GetSessionResponseAsync(
                        chatSessionId,
                        cancellationToken);
                }

                var latestNow = DateTime.UtcNow;

                if (latestSession.ExpiresAt <= latestNow)
                {
                    await TryExpireSessionAsync(
                        chatSessionId,
                        latestNow,
                        cancellationToken);

                    return await GetSessionResponseAsync(
                        chatSessionId,
                        cancellationToken);
                }

                throw new InvalidOperationException(
                    "The chat session could not be closed. Refresh and try again.");
            }

            return await GetSessionResponseAsync(
                chatSessionId,
                cancellationToken);
        }


        public async Task<IReadOnlyCollection<ChatSessionLifecycleEvent>>
            ProcessDueSessionsAsync(
                CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;

            var inactivityCutoff = now.AddMinutes(
                -NoResponseTimeoutMinutes);

            var candidates = await _dbContext.ChatSessions
                .AsNoTracking()
                .Where(session =>
                    (
                        session.Status == ChatStatus.WaitingForAdmin ||
                        session.Status == ChatStatus.Active
                    )
                    &&
                    (
                        session.ExpiresAt <= now
                        ||
                        (
                            session.Status == ChatStatus.Active
                            &&
                            session.LastAdminMessageAt.HasValue
                            &&
                            session.LastAdminMessageAt.Value <= inactivityCutoff
                            &&
                            (
                                !session.LastUserMessageAt.HasValue
                                ||
                                session.LastUserMessageAt.Value <
                                    session.LastAdminMessageAt.Value
                            )
                        )
                    ))
                .OrderBy(session => session.ExpiresAt)
                .ThenBy(session => session.LastAdminMessageAt)
                .Take(ProcessingBatchSize)
                .Select(session => new DueSessionCandidate(
                    session.Id,
                    session.ExpiresAt,
                    session.LastAdminMessageAt,
                    session.LastUserMessageAt))
                .ToListAsync(cancellationToken);

            if (candidates.Count == 0)
            {
                return Array.Empty<ChatSessionLifecycleEvent>();
            }

            var processedEvents =
                new List<ChatSessionLifecycleEvent>();

            foreach (var candidate in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var lifecycleEvent =
                    await ProcessCandidateAsync(
                        candidate,
                        cancellationToken);

                if (lifecycleEvent is not null)
                {
                    processedEvents.Add(lifecycleEvent);
                }
            }

            return processedEvents;
        }


        private async Task<ChatSessionLifecycleEvent?>
            ProcessCandidateAsync(
                DueSessionCandidate candidate,
                CancellationToken cancellationToken)
        {
            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(
                    cancellationToken);

            var now = DateTime.UtcNow;

            var isExpired = candidate.ExpiresAt <= now;

            int affectedRows;

            if (isExpired)
            {
                affectedRows = await _dbContext.ChatSessions
                    .Where(session =>
                        session.Id == candidate.Id &&
                        (
                            session.Status == ChatStatus.WaitingForAdmin ||
                            session.Status == ChatStatus.Active
                        ) &&
                        session.ExpiresAt <= now)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                session => session.Status,
                                ChatStatus.Expired)
                            .SetProperty(
                                session => session.CloseReason,
                                (ChatCloseReason?)
                                    ChatCloseReason.MaxDurationReached)
                            .SetProperty(
                                session => session.ClosedAt,
                                (DateTime?)now)
                            .SetProperty(
                                session => session.LastActivityAt,
                                now),
                        cancellationToken);
            }
            else
            {

                if (!candidate.LastAdminMessageAt.HasValue)
                {
                    await transaction.RollbackAsync(
                        cancellationToken);

                    return null;
                }

                var inactivityCutoff = now.AddMinutes(
                    -NoResponseTimeoutMinutes);


                affectedRows = await _dbContext.ChatSessions
                    .Where(session =>
                        session.Id == candidate.Id &&
                        session.Status == ChatStatus.Active &&
                        session.ExpiresAt > now &&
                        session.LastAdminMessageAt ==
                            candidate.LastAdminMessageAt &&
                        session.LastUserMessageAt ==
                            candidate.LastUserMessageAt &&
                        session.LastAdminMessageAt.HasValue &&
                        session.LastAdminMessageAt.Value <=
                            inactivityCutoff &&
                        (
                            !session.LastUserMessageAt.HasValue ||
                            session.LastUserMessageAt.Value <
                                session.LastAdminMessageAt.Value
                        ))
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                session => session.Status,
                                ChatStatus.Closed)
                            .SetProperty(
                                session => session.CloseReason,
                                (ChatCloseReason?)
                                    ChatCloseReason.NoResponseTimeout)
                            .SetProperty(
                                session => session.ClosedAt,
                                (DateTime?)now)
                            .SetProperty(
                                session => session.LastActivityAt,
                                now),
                        cancellationToken);
            }


            if (affectedRows == 0)
            {
                await transaction.RollbackAsync(
                    cancellationToken);

                return null;
            }

            ChatMessageResponse? systemMessageResponse = null;


            if (!isExpired)
            {
                var systemMessage = new ChatMessage
                {
                    Id = Guid.NewGuid(),

                    ChatSessionId = candidate.Id,

                    SenderUserId = null,
                    SenderType = SenderType.System,

                    MessageType = MessageType.System,

                    Content = NoResponseMessage,

                    SentAt = now,
                    SeenAt = null
                };

                await _dbContext.ChatMessages.AddAsync(
                    systemMessage,
                    cancellationToken);

                await _dbContext.SaveChangesAsync(
                    cancellationToken);

                systemMessageResponse =
                    MapToMessageResponse(systemMessage);
            }

            var sessionResponse =
                await GetSessionResponseAsync(
                    candidate.Id,
                    cancellationToken);

            await transaction.CommitAsync(
                cancellationToken);

            return new ChatSessionLifecycleEvent(
                sessionResponse,
                systemMessageResponse);
        }


        private Task<int> TryExpireSessionAsync(
            Guid sessionId,
            DateTime now,
            CancellationToken cancellationToken)
        {
            return _dbContext.ChatSessions
                .Where(session =>
                    session.Id == sessionId &&
                    (
                        session.Status == ChatStatus.WaitingForAdmin ||
                        session.Status == ChatStatus.Active
                    ) &&
                    session.ExpiresAt <= now)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            session => session.Status,
                            ChatStatus.Expired)
                        .SetProperty(
                            session => session.CloseReason,
                            (ChatCloseReason?)
                                ChatCloseReason.MaxDurationReached)
                        .SetProperty(
                            session => session.ClosedAt,
                            (DateTime?)now)
                        .SetProperty(
                            session => session.LastActivityAt,
                            now),
                    cancellationToken);
        }


        private async Task<ChatSessionResponse> GetSessionResponseAsync(
            Guid sessionId,
            CancellationToken cancellationToken)
        {
            var response = await (
                from session in _dbContext.ChatSessions.AsNoTracking()

                join user in _dbContext.Users.AsNoTracking()
                    on session.UserId equals user.Id

                join assignedAdmin in _dbContext.Users.AsNoTracking()
                    on session.AssignedAdminId equals
                        (Guid?)assignedAdmin.Id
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


        private static ChatMessageResponse MapToMessageResponse(
            ChatMessage message)
        {
            return new ChatMessageResponse
            {
                Id = message.Id,

                ChatSessionId = message.ChatSessionId,

                SenderUserId = message.SenderUserId,

                SenderType = message.SenderType.ToString(),

                MessageType = message.MessageType.ToString(),

                Content = message.Content ?? string.Empty,

                SentAtUtc = message.SentAt,

                SeenAtUtc = message.SeenAt
            };
        }

        private sealed record DueSessionCandidate(
            Guid Id,
            DateTime ExpiresAt,
            DateTime? LastAdminMessageAt,
            DateTime? LastUserMessageAt);
    }
}

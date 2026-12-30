using LiveChat.Application.ChatMessages.DTOs;
using LiveChat.Application.ChatMessages.Interfaces;
using LiveChat.Domain.Entities;
using LiveChat.Domain.Enums;
using LiveChat.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LiveChat.Infrastructure.Services
{
    public class ChatMessageService : IChatMessageService
    {
        private readonly ApplicationDbContext _dbContext;

        public ChatMessageService(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<ChatMessageResponse> SendTextMessageAsync(
            Guid chatSessionId,
            Guid senderId,
            SenderType senderType,
            string content,
            CancellationToken cancellationToken = default)
        {
            if (senderType != SenderType.User &&
                senderType != SenderType.Admin)
            {
                throw new ArgumentException("Invalid sender type.");
            }

            if (string.IsNullOrWhiteSpace(content))
            {
                throw new ArgumentException(
                    "Message content cannot be empty.");
            }

            content = content.Trim();

            if (content.Length > 4000)
            {
                throw new ArgumentException(
                    "Message cannot exceed 4000 characters.");
            }

            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(
                    cancellationToken);

            var session = await _dbContext.ChatSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == chatSessionId,
                    cancellationToken);

            if (session is null)
            {
                throw new KeyNotFoundException(
                    "Chat session was not found.");
            }

            ValidateSessionOwnership(session, senderId, senderType);

            if (!IsOpen(session.Status))
            {
                throw new InvalidOperationException(
                    "Cannot send messages in a closed session.");
            }

            var now = DateTime.UtcNow;

            if (session.ExpiresAt <= now)
            {
                await ExpireSessionAsync(
                    session.Id,
                    now,
                    cancellationToken);

                await transaction.CommitAsync(cancellationToken);

                throw new InvalidOperationException(
                    "Chat session has expired.");
            }

            if (senderType == SenderType.Admin &&
                session.Status != ChatStatus.Active)
            {
                throw new InvalidOperationException(
                    "The Admin must assign the chat session first.");
            }

            if (senderType == SenderType.User)
            {
                var settings = await _dbContext.ChatSettings
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        x => x.Id == 1,
                        cancellationToken);

                if (settings is null)
                {
                    throw new InvalidOperationException(
                        "Chat settings were not found.");
                }

                if (content.Length > settings.MaxUserMessageLength)
                {
                    throw new ArgumentException(
                        $"Message cannot exceed " +
                        $"{settings.MaxUserMessageLength} characters.");
                }
            }

            var affectedRows = await UpdateSessionActivityAsync(
                chatSessionId,
                senderId,
                senderType,
                now,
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
                    throw new KeyNotFoundException(
                        "Chat session was not found.");
                }

                ValidateSessionOwnership(
                    latestSession,
                    senderId,
                    senderType);

                var failureTime = DateTime.UtcNow;

                if (IsOpen(latestSession.Status) &&
                    latestSession.ExpiresAt <= failureTime)
                {
                    await ExpireSessionAsync(
                        latestSession.Id,
                        failureTime,
                        cancellationToken);

                    await transaction.CommitAsync(cancellationToken);

                    throw new InvalidOperationException(
                        "Chat session has expired.");
                }

                if (!IsOpen(latestSession.Status))
                {
                    throw new InvalidOperationException(
                        "Cannot send messages in a closed session.");
                }

                if (senderType == SenderType.Admin &&
                    latestSession.Status != ChatStatus.Active)
                {
                    throw new InvalidOperationException(
                        "The Admin must assign the chat session first.");
                }

                throw new InvalidOperationException(
                    "The message could not be sent. Refresh and try again.");
            }

            var message = new ChatMessage
            {
                Id = Guid.NewGuid(),
                ChatSessionId = chatSessionId,
                SenderUserId = senderId,
                SenderType = senderType,
                MessageType = MessageType.Text,
                Content = content,
                SentAt = now,
                SeenAt = null
            };

            await _dbContext.ChatMessages.AddAsync(
                message,
                cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return MapToResponse(message);
        }

        public async Task<IReadOnlyCollection<ChatMessageResponse>>
            GetMessagesAsync(
                Guid chatSessionId,
                Guid requesterId,
                SenderType requesterType,
                int page,
                int pageSize,
                CancellationToken cancellationToken = default)
        {
            if (page < 1)
            {
                throw new ArgumentException(
                    "Page must be greater than zero.");
            }

            if (pageSize < 1 || pageSize > 100)
            {
                throw new ArgumentException(
                    "Page size must be between 1 and 100.");
            }

            var skipCount = (long)(page - 1) * pageSize;

            if (skipCount > int.MaxValue)
            {
                throw new ArgumentException(
                    "Requested page is too large.");
            }

            var session = await _dbContext.ChatSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == chatSessionId,
                    cancellationToken);

            if (session is null)
            {
                throw new KeyNotFoundException(
                    "Chat session was not found.");
            }

            ValidateSessionOwnership(
                session,
                requesterId,
                requesterType);

            var messages = await _dbContext.ChatMessages
                .AsNoTracking()
                .Include(message => message.Attachments)
                .Where(message =>
                    message.ChatSessionId == chatSessionId)
                .OrderByDescending(message => message.SentAt)
                .ThenByDescending(message => message.Id)
                .Skip((int)skipCount)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            return messages
                .OrderBy(message => message.SentAt)
                .ThenBy(message => message.Id)
                .Select(MapToResponse)
                .ToArray();
        }

        public async Task<MessagesSeenResponse> MarkMessagesSeenAsync(
            Guid chatSessionId,
            Guid requesterId,
            SenderType requesterType,
            IReadOnlyCollection<Guid> messageIds,
            CancellationToken cancellationToken = default)
        {
            if (requesterType != SenderType.User &&
                requesterType != SenderType.Admin)
            {
                throw new UnauthorizedAccessException(
                    "Invalid requester type.");
            }

            if (messageIds is null)
            {
                throw new ArgumentNullException(nameof(messageIds));
            }

            var ids = messageIds
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToArray();

            if (ids.Length > 100)
            {
                throw new ArgumentException(
                    "You cannot mark more than 100 messages as seen at once.");
            }

            if (ids.Length == 0)
            {
                return new MessagesSeenResponse(
                    chatSessionId,
                    Array.Empty<Guid>(),
                    null);
            }

            var session = await _dbContext.ChatSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == chatSessionId,
                    cancellationToken);

            if (session is null)
            {
                throw new KeyNotFoundException(
                    "Chat session was not found.");
            }

            ValidateSessionOwnership(
                session,
                requesterId,
                requesterType);

            var unseenMessages = await _dbContext.ChatMessages
                .Where(message =>
                    message.ChatSessionId == chatSessionId &&
                    ids.Contains(message.Id) &&
                    message.SeenAt == null &&
                    message.SenderType != requesterType &&
                    message.SenderType != SenderType.System)
                .ToListAsync(cancellationToken);

            if (unseenMessages.Count == 0)
            {
                return new MessagesSeenResponse(
                    chatSessionId,
                    Array.Empty<Guid>(),
                    null);
            }

            var seenAtUtc = DateTime.UtcNow;

            foreach (var message in unseenMessages)
            {
                message.SeenAt = seenAtUtc;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            var updatedMessageIds = unseenMessages
                .Select(message => message.Id)
                .ToArray();

            return new MessagesSeenResponse(
                chatSessionId,
                updatedMessageIds,
                seenAtUtc);
        }

        private Task<int> UpdateSessionActivityAsync(
            Guid chatSessionId,
            Guid senderId,
            SenderType senderType,
            DateTime now,
            CancellationToken cancellationToken)
        {
            var query = _dbContext.ChatSessions
                .Where(session =>
                    session.Id == chatSessionId &&
                    session.ExpiresAt > now &&
                    (session.Status == ChatStatus.WaitingForAdmin ||
                     session.Status == ChatStatus.Active));

            if (senderType == SenderType.User)
            {
                return query
                    .Where(session => session.UserId == senderId)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                session => session.LastActivityAt,
                                now)
                            .SetProperty(
                                session => session.LastUserMessageAt,
                                (DateTime?)now),
                        cancellationToken);
            }

            return query
                .Where(session =>
                    session.AssignedAdminId == senderId &&
                    session.Status == ChatStatus.Active)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            session => session.LastActivityAt,
                            now)
                        .SetProperty(
                            session => session.LastAdminMessageAt,
                            (DateTime?)now),
                    cancellationToken);
        }

        private Task ExpireSessionAsync(
            Guid sessionId,
            DateTime now,
            CancellationToken cancellationToken)
        {
            return _dbContext.ChatSessions
                .Where(session =>
                    session.Id == sessionId &&
                    (session.Status == ChatStatus.WaitingForAdmin ||
                     session.Status == ChatStatus.Active) &&
                    session.ExpiresAt <= now)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            session => session.Status,
                            ChatStatus.Expired)
                        .SetProperty(
                            session => session.CloseReason,
                            (ChatCloseReason?)ChatCloseReason.MaxDurationReached)
                        .SetProperty(
                            session => session.ClosedAt,
                            (DateTime?)now)
                        .SetProperty(
                            session => session.LastActivityAt,
                            now),
                    cancellationToken);
        }

        private static void ValidateSessionOwnership(
            ChatSession session,
            Guid requesterId,
            SenderType requesterType)
        {
            var hasAccess = requesterType switch
            {
                SenderType.User => session.UserId == requesterId,
                SenderType.Admin =>
                    session.AssignedAdminId == requesterId,
                _ => false
            };

            if (!hasAccess)
            {
                throw new UnauthorizedAccessException(
                    "You cannot access this chat session.");
            }
        }

        private static bool IsOpen(ChatStatus status)
        {
            return status == ChatStatus.WaitingForAdmin ||
                   status == ChatStatus.Active;
        }

        private static ChatMessageResponse MapToResponse(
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
                SeenAtUtc = message.SeenAt,
                Attachments = message.Attachments
                    .Select(attachment => new ChatAttachmentResponse
                    {
                        Id = attachment.Id,
                        AttachmentType =
                            attachment.AttachmentType.ToString(),
                        OriginalFileName = attachment.OriginalFileName,
                        ContentType = attachment.ContentType,
                        SizeInBytes = attachment.SizeInBytes,
                        UploadedAtUtc = attachment.UploadedAt,
                        DurationSeconds = attachment.DurationSeconds
                    })
                    .ToArray()
            };
        }
    }
}
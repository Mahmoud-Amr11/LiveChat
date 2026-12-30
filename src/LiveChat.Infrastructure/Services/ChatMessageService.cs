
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
            ValidateSenderType(senderType);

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

            ValidateSessionOwnership(
                session,
                senderId,
                senderType);

            if (session.Status != ChatStatus.WaitingForAdmin &&
                session.Status != ChatStatus.Active)
            {
                throw new InvalidOperationException(
                    "Cannot send messages in a closed session.");
            }

            if (senderType == SenderType.Admin &&
                session.Status != ChatStatus.Active)
            {
                throw new InvalidOperationException(
                    "The Admin must assign the chat session first.");
            }

            var now = DateTime.UtcNow;


            if (session.ExpiresAt <= now)
            {
                await ExpireSessionAsync(
                    chatSessionId,
                    now,
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                throw new InvalidOperationException(
                    "Chat session has expired.");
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



            int affectedRows;

            if (senderType == SenderType.User)
            {
                affectedRows = await _dbContext.ChatSessions
                    .Where(x =>
                        x.Id == chatSessionId &&
                        x.UserId == senderId &&
                        x.ExpiresAt > now &&
                        (
                            x.Status == ChatStatus.WaitingForAdmin ||
                            x.Status == ChatStatus.Active
                        ))
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                x => x.LastActivityAt,
                                now)
                            .SetProperty(
                                x => x.LastUserMessageAt,
                                (DateTime?)now),
                        cancellationToken);
            }
            else
            {
                affectedRows = await _dbContext.ChatSessions
                    .Where(x =>
                        x.Id == chatSessionId &&
                        x.AssignedAdminId == senderId &&
                        x.Status == ChatStatus.Active &&
                        x.ExpiresAt > now)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(
                                x => x.LastActivityAt,
                                now)
                            .SetProperty(
                                x => x.LastAdminMessageAt,
                                (DateTime?)now),
                        cancellationToken);
            }

            if (affectedRows == 0)
            {
                await ThrowSendFailureAsync(
                    chatSessionId,
                    senderId,
                    senderType,
                    cancellationToken);


                throw new InvalidOperationException(
                    "The chat session could not be updated.");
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

            await _dbContext.SaveChangesAsync(
                cancellationToken);

            await transaction.CommitAsync(
                cancellationToken);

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
            ValidateSenderType(requesterType);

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

            if ((long)(page - 1) * pageSize > int.MaxValue)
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
                .Where(x => x.ChatSessionId == chatSessionId)
                .OrderByDescending(x => x.SentAt)
                .ThenByDescending(x => x.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            return messages
                .OrderBy(x => x.SentAt)
                .ThenBy(x => x.Id)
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
            ValidateSenderType(requesterType);

            if (messageIds is null)
            {
                throw new ArgumentNullException(
                    nameof(messageIds));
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

            await _dbContext.SaveChangesAsync(
                cancellationToken);

            var updatedMessageIds = unseenMessages
                .Select(message => message.Id)
                .ToArray();

            return new MessagesSeenResponse(
                chatSessionId,
                updatedMessageIds,
                seenAtUtc);
        }


        private async Task ExpireSessionAsync(
            Guid chatSessionId,
            DateTime now,
            CancellationToken cancellationToken)
        {
            await _dbContext.ChatSessions
                .Where(session =>
                    session.Id == chatSessionId &&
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


        private async Task ThrowSendFailureAsync(
            Guid chatSessionId,
            Guid senderId,
            SenderType senderType,
            CancellationToken cancellationToken)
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

            if (latestSession.Status != ChatStatus.WaitingForAdmin &&
                latestSession.Status != ChatStatus.Active)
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

            var now = DateTime.UtcNow;

            if (latestSession.ExpiresAt <= now)
            {
                await ExpireSessionAsync(
                    chatSessionId,
                    now,
                    cancellationToken);

                throw new InvalidOperationException(
                    "Chat session has expired.");
            }

            throw new InvalidOperationException(
                "The chat session changed while sending the message. Please try again.");
        }


        private static void ValidateSenderType(SenderType senderType)
        {
            if (senderType != SenderType.User &&
                senderType != SenderType.Admin)
            {
                throw new UnauthorizedAccessException(
                    "Invalid sender type.");
            }
        }

        private static void ValidateSessionOwnership(
            ChatSession session,
            Guid senderId,
            SenderType senderType)
        {
            if (senderType == SenderType.User &&
                session.UserId != senderId)
            {
                throw new UnauthorizedAccessException(
                    "You cannot access another user's chat session.");
            }

            if (senderType == SenderType.Admin &&
                session.AssignedAdminId != senderId)
            {
                throw new UnauthorizedAccessException(
                    "You are not assigned to this chat session.");
            }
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

                SeenAtUtc = message.SeenAt
            };
        }
    }
}

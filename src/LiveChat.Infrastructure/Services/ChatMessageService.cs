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
                throw new ArgumentException(
                    "Invalid sender type.");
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


            var session = await _dbContext.ChatSessions
                .FirstOrDefaultAsync(
                    x => x.Id == chatSessionId,
                    cancellationToken);

            if (session is null)
            {
                throw new KeyNotFoundException(
                    "Chat session was not found.");
            }


            if (senderType == SenderType.User &&
                session.UserId != senderId)
            {
                throw new UnauthorizedAccessException(
                    "You cannot send messages in another user's session.");
            }

            if (senderType == SenderType.Admin &&
                session.AssignedAdminId != senderId)
            {
                throw new UnauthorizedAccessException(
                    "You are not assigned to this chat session.");
            }

            var now = DateTime.UtcNow;


            if (session.ExpiresAt <= now &&
                (session.Status == ChatStatus.WaitingForAdmin ||
                 session.Status == ChatStatus.Active))
            {
                session.Status = ChatStatus.Expired;
                session.CloseReason =
                    ChatCloseReason.MaxDurationReached;
                session.ClosedAt = now;
                session.LastActivityAt = now;

                await _dbContext.SaveChangesAsync(
                    cancellationToken);

                throw new InvalidOperationException(
                    "Chat session has expired.");
            }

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


            var message = new ChatMessage
            {
                Id = Guid.NewGuid(),
                ChatSessionId = session.Id,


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


            session.LastActivityAt = now;

            if (senderType == SenderType.User)
            {
                session.LastUserMessageAt = now;
            }
            else
            {
                session.LastAdminMessageAt = now;
            }


            await _dbContext.SaveChangesAsync(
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


            var canAccess =
                requesterType == SenderType.User
                    ? session.UserId == requesterId
                    : requesterType == SenderType.Admin &&
                      session.AssignedAdminId == requesterId;

            if (!canAccess)
            {
                throw new UnauthorizedAccessException(
                    "You cannot access this chat session.");
            }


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

            var canAccess =
                requesterType == SenderType.User
                    ? session.UserId == requesterId
                    : session.AssignedAdminId == requesterId;

            if (!canAccess)
            {
                throw new UnauthorizedAccessException(
                    "You cannot access this chat session.");
            }

            // Only mark messages received from the other participant.
            // System messages are excluded.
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

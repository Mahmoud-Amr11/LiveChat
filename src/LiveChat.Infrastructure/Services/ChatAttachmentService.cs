using LiveChat.Application.ChatMessages.DTOs;
using LiveChat.Application.ChatMessages.Interfaces;
using LiveChat.Domain.Entities;
using LiveChat.Domain.Enums;
using LiveChat.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LiveChat.Infrastructure.Services
{
    public sealed class ChatAttachmentService : IChatAttachmentService
    {
        private const long MaxFileSizeInBytes = 10 * 1024 * 1024;

        private readonly ApplicationDbContext _dbContext;
        private readonly IChatAttachmentStorage _storage;
        private readonly ILogger<ChatAttachmentService> _logger;

        public ChatAttachmentService(
            ApplicationDbContext dbContext,
            IChatAttachmentStorage storage,
            ILogger<ChatAttachmentService> logger)
        {
            _dbContext = dbContext;
            _storage = storage;
            _logger = logger;
        }

        public async Task<ChatMessageResponse> UploadAsync(
            Guid chatSessionId,
            Guid senderId,
            SenderType senderType,
            Stream fileStream,
            string originalFileName,
            string contentType,
            AttachmentType attachmentType,
            int? durationSeconds = null,
            CancellationToken cancellationToken = default)
        {
            ValidateSenderType(senderType);

            ArgumentNullException.ThrowIfNull(fileStream);

            if (!fileStream.CanRead || !fileStream.CanSeek)
            {
                throw new ArgumentException(
                    "The file stream must support reading and seeking.");
            }

            var fileSize = fileStream.Length - fileStream.Position;

            if (fileSize <= 0)
            {
                throw new ArgumentException(
                    "The uploaded file is empty.");
            }

            if (fileSize > MaxFileSizeInBytes)
            {
                throw new ArgumentException(
                    "File size cannot exceed 10 MB.");
            }

            var safeFileName = SanitizeFileName(originalFileName);
            var normalizedContentType = NormalizeContentType(contentType);

            ValidateAttachment(
                safeFileName,
                normalizedContentType,
                attachmentType,
                durationSeconds);

            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(
                    cancellationToken);

            string? storageKey = null;

            try
            {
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

                if (!IsOpen(session.Status))
                {
                    throw new InvalidOperationException(
                        "Cannot upload attachments to a closed session.");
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
                            "Cannot upload attachments to a closed session.");
                    }

                    if (senderType == SenderType.Admin &&
                        latestSession.Status != ChatStatus.Active)
                    {
                        throw new InvalidOperationException(
                            "The Admin must assign the chat session first.");
                    }

                    throw new InvalidOperationException(
                        "The attachment could not be uploaded. Refresh and try again.");
                }

                storageKey = await _storage.SaveAsync(
                    fileStream,
                    cancellationToken);

                var message = new ChatMessage
                {
                    Id = Guid.NewGuid(),
                    ChatSessionId = chatSessionId,
                    SenderUserId = senderId,
                    SenderType = senderType,
                    MessageType = MessageType.Attachment,
                    Content = null,
                    SentAt = now,
                    SeenAt = null
                };

                var attachment = new ChatAttachment
                {
                    Id = Guid.NewGuid(),
                    ChatMessageId = message.Id,
                    AttachmentType = attachmentType,
                    OriginalFileName = safeFileName,
                    ContentType = normalizedContentType,
                    SizeInBytes = fileSize,
                    StorageKey = storageKey,
                    UploadedAt = now,
                    DurationSeconds = durationSeconds
                };

                message.Attachments.Add(attachment);

                await _dbContext.ChatMessages.AddAsync(
                    message,
                    cancellationToken);

                await _dbContext.SaveChangesAsync(cancellationToken);

                await transaction.CommitAsync(cancellationToken);

                return MapToMessageResponse(message);
            }
            catch
            {
                if (!string.IsNullOrWhiteSpace(storageKey))
                {
                    try
                    {
                        await _storage.DeleteAsync(
                            storageKey,
                            CancellationToken.None);
                    }
                    catch (Exception cleanupException)
                    {
                        _logger.LogError(
                            cleanupException,
                            "Failed to clean up an attachment after upload failure.");
                    }
                }

                throw;
            }
        }

        public async Task<(
            Stream Content,
            string FileName,
            string ContentType,
            long SizeInBytes
        )?> DownloadAsync(
            Guid attachmentId,
            Guid requesterId,
            SenderType requesterType,
            CancellationToken cancellationToken = default)
        {
            ValidateSenderType(requesterType);

            var attachment = await _dbContext.ChatAttachments
                .AsNoTracking()
                .Include(x => x.ChatMessage)
                .ThenInclude(x => x.ChatSession)
                .FirstOrDefaultAsync(
                    x => x.Id == attachmentId,
                    cancellationToken);

            if (attachment is null)
            {
                return null;
            }

            ValidateSessionOwnership(
                attachment.ChatMessage.ChatSession,
                requesterId,
                requesterType);

            var fileStream = await _storage.OpenReadAsync(
                attachment.StorageKey,
                cancellationToken);

            if (fileStream is null)
            {
                return null;
            }

            return (
                fileStream,
                attachment.OriginalFileName,
                attachment.ContentType,
                attachment.SizeInBytes
            );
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

        private static void ValidateAttachment(
            string fileName,
            string contentType,
            AttachmentType attachmentType,
            int? durationSeconds)
        {
            var extension = Path.GetExtension(fileName)
                .ToLowerInvariant();

            if (!IsAllowedFileType(
                attachmentType,
                extension,
                contentType))
            {
                throw new ArgumentException(
                    "The uploaded file type is not allowed.");
            }

            if (attachmentType == AttachmentType.Voice)
            {
                if (!durationSeconds.HasValue ||
                    durationSeconds.Value <= 0)
                {
                    throw new ArgumentException(
                        "Voice recordings must have a valid duration.");
                }
            }
            else if (durationSeconds.HasValue)
            {
                throw new ArgumentException(
                    "Duration is only supported for voice recordings.");
            }
        }

        private static bool IsAllowedFileType(
            AttachmentType attachmentType,
            string extension,
            string contentType)
        {
            return attachmentType switch
            {
                AttachmentType.Image => Matches(
                    extension,
                    contentType,
                    (".jpg", "image/jpeg"),
                    (".jpeg", "image/jpeg"),
                    (".png", "image/png"),
                    (".gif", "image/gif"),
                    (".webp", "image/webp")),

                AttachmentType.Document => Matches(
                    extension,
                    contentType,
                    (".pdf", "application/pdf"),
                    (".txt", "text/plain"),
                    (".doc", "application/msword"),
                    (".docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
                    (".xls", "application/vnd.ms-excel"),
                    (".xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
                    (".csv", "text/csv")),

                AttachmentType.Voice => Matches(
                    extension,
                    contentType,
                    (".mp3", "audio/mpeg"),
                    (".wav", "audio/wav"),
                    (".wav", "audio/x-wav"),
                    (".ogg", "audio/ogg"),
                    (".webm", "audio/webm"),
                    (".m4a", "audio/mp4"),
                    (".m4a", "audio/x-m4a"),
                    (".mp4", "audio/mp4")),

                _ => false
            };
        }

        private static bool Matches(
            string extension,
            string contentType,
            params (string Extension, string ContentType)[] allowedTypes)
        {
            return allowedTypes.Any(x =>
                x.Extension == extension &&
                x.ContentType == contentType);
        }

        private static string SanitizeFileName(string originalFileName)
        {
            if (string.IsNullOrWhiteSpace(originalFileName))
            {
                throw new ArgumentException(
                    "File name is required.");
            }

            var normalizedName = originalFileName
                .Trim()
                .Replace('\\', '/');

            var safeFileName = Path.GetFileName(normalizedName);

            if (string.IsNullOrWhiteSpace(safeFileName) ||
                safeFileName.Length > 255)
            {
                throw new ArgumentException(
                    "Invalid file name.");
            }

            return safeFileName;
        }

        private static string NormalizeContentType(string contentType)
        {
            if (string.IsNullOrWhiteSpace(contentType))
            {
                throw new ArgumentException(
                    "Content type is required.");
            }

            return contentType
                .Split(';', 2)[0]
                .Trim()
                .ToLowerInvariant();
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
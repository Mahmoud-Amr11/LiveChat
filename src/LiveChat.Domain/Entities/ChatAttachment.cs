using LiveChat.Domain.Enums;

namespace LiveChat.Domain.Entities
{
    public class ChatAttachment
    {
        public Guid Id { get; set; }
        public Guid ChatMessageId { get; set; }
        public AttachmentType AttachmentType { get; set; }
        public string OriginalFileName { get; set; } = null!;
        public string ContentType { get; set; } = null!;
        public long SizeInBytes { get; set; }
        public string StorageKey { get; set; } = null!;
        public DateTime UploadedAt { get; set; }
        public int? DurationSeconds { get; set; }


        public ChatMessage ChatMessage { get; set; } = null!;
    }
}

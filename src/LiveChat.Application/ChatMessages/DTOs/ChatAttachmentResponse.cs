namespace LiveChat.Application.ChatMessages.DTOs
{
    public class ChatAttachmentResponse
    {
        public Guid Id { get; set; }

        public string AttachmentType { get; set; } = string.Empty;

        public string OriginalFileName { get; set; } = string.Empty;

        public string ContentType { get; set; } = string.Empty;

        public long SizeInBytes { get; set; }

        public DateTime UploadedAtUtc { get; set; }

        public int? DurationSeconds { get; set; }
    }
}
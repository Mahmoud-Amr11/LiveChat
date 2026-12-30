namespace LiveChat.Application.ChatMessages.DTOs
{
    public class ChatMessageResponse
    {
        public Guid Id { get; set; }

        public Guid ChatSessionId { get; set; }

        public Guid? SenderUserId { get; set; }

        public string SenderType { get; set; } = string.Empty;

        public string MessageType { get; set; } = string.Empty;

        public string Content { get; set; } = string.Empty;

        public DateTime SentAtUtc { get; set; }

        public DateTime? SeenAtUtc { get; set; }

        public string DeliveryStatus =>
            SeenAtUtc.HasValue ? "Seen" : "Sent";

        public IReadOnlyCollection<ChatAttachmentResponse> Attachments
        { get; set; } = Array.Empty<ChatAttachmentResponse>();
    }
}
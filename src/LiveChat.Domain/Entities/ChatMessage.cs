using LiveChat.Domain.Enums;

namespace LiveChat.Domain.Entities
{
    public class ChatMessage
    {
        public Guid Id { get; set; }
        public Guid ChatSessionId { get; set; }
        public Guid? SenderUserId { get; set; }
        public SenderType SenderType { get; set; }
        public MessageType MessageType { get; set; }
        public string? Content { get; set; }
        public DateTime SentAt { get; set; }
        public DateTime? SeenAt { get; set; }

        public ChatSession ChatSession { get; set; } = null!;

        public ICollection<ChatAttachment> Attachments { get; set; }
            = new List<ChatAttachment>();
    }

}

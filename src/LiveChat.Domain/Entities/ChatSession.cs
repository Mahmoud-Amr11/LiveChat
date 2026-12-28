using LiveChat.Domain.Enums;

namespace LiveChat.Domain.Entities
{

    public class ChatSession
    {
        public Guid Id { get; set; }

        public Guid UserId { get; set; }

        public Guid? AssignedAdminId { get; set; }

        public ChatStatus Status { get; set; }
            = ChatStatus.WaitingForAdmin;

        public DateTime CreatedAt { get; set; }

        public DateTime LastActivityAt { get; set; }

        public DateTime ExpiresAt { get; set; }

        public DateTime? ClosedAt { get; set; }

        public ChatCloseReason? CloseReason { get; set; }


        // Used for the one-minute no-response rule
        public DateTime? LastAdminMessageAt { get; set; }

        public DateTime? LastUserMessageAt { get; set; }


        public ICollection<ChatMessage> Messages { get; set; }
            = new List<ChatMessage>();
    }

}

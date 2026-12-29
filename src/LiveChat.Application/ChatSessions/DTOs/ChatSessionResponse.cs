namespace LiveChat.Application.ChatSessions.DTOs
{
    public class ChatSessionResponse
    {
        public Guid Id { get; set; }

        public Guid UserId { get; set; }

        public string UserDisplayName { get; set; } = string.Empty;

        public string UserEmail { get; set; } = string.Empty;

        public Guid? AssignedAdminId { get; set; }

        public string? AssignedAdminDisplayName { get; set; }

        public string Status { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; }

        public DateTime LastActivityAtUtc { get; set; }

        public DateTime ExpiresAtUtc { get; set; }

        public DateTime? ClosedAtUtc { get; set; }

        public string? CloseReason { get; set; }

        public DateTime? LastAdminMessageAtUtc { get; set; }

        public DateTime? LastUserMessageAtUtc { get; set; }
    }
}

namespace LiveChat.Domain.Entities
{
    public class ChatSettings
    {
        public int Id { get; set; }
        public int MaxUserMessageLength { get; set; }
        public int MaxUserChatDurationMinutes { get; set; }
        public DateTime UpdatedAt { get; set; }


        public Guid? UpdatedByAdminId { get; set; }
    }
}

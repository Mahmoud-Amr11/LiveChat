namespace LiveChat.Application.ChatSettings.DTOs
{
    public class ChatSettingsResponse
    {
        public int MaxUserMessageLength { get; set; }

        public int MaxUserChatDurationMinutes { get; set; }

        public DateTime UpdatedAtUtc { get; set; }
    }
}

using System.ComponentModel.DataAnnotations;

namespace LiveChat.Application.ChatSettings.DTOs
{
    public class UpdateChatSettingsRequest
    {
        [Range(1, 4000)]
        public int MaxUserMessageLength { get; set; }

        [Range(1, int.MaxValue)]
        public int MaxUserChatDurationMinutes { get; set; }
    }
}

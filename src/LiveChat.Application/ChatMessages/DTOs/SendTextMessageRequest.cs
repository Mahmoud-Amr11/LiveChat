using System.ComponentModel.DataAnnotations;

namespace LiveChat.Application.ChatMessages.DTOs
{
    public class SendTextMessageRequest
    {
        [Required]
        [StringLength(4000, MinimumLength = 1)]
        public string Content { get; set; } = string.Empty;
    }
}

namespace LiveChat.Application.Authentication.DTOs
{
    public class AuthResponse
    {
        public Guid UserId { get; set; }

        public string DisplayName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string AccessToken { get; set; } = string.Empty;

        public DateTime ExpiresAtUtc { get; set; }

        public IReadOnlyCollection<string> Roles { get; set; }
            = Array.Empty<string>();
    }
}

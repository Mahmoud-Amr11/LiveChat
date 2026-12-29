namespace LiveChat.Application.Authentication.DTOs
{
    public class AuthResult
    {
        public bool Succeeded { get; private set; }

        public AuthResponse? Data { get; private set; }

        public IReadOnlyCollection<string> Errors { get; private set; }
            = Array.Empty<string>();

        public static AuthResult Success(AuthResponse data)
        {
            return new AuthResult
            {
                Succeeded = true,
                Data = data
            };
        }

        public static AuthResult Failure(IEnumerable<string> errors)
        {
            return new AuthResult
            {
                Succeeded = false,
                Errors = errors.ToArray()
            };
        }
    }
}

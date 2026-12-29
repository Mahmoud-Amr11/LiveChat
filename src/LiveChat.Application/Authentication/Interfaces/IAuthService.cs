using LiveChat.Application.Authentication.DTOs;

namespace LiveChat.Application.Authentication.Interfaces
{
    public interface IAuthService
    {
        Task<AuthResult> RegisterAsync(RegisterRequest request);

        Task<AuthResult> LoginAsync(LoginRequest request);
    }
}

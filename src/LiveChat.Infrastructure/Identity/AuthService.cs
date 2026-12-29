using LiveChat.Application.Authentication;
using LiveChat.Application.Authentication.DTOs;
using LiveChat.Application.Authentication.Interfaces;
using LiveChat.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;

namespace LiveChat.Infrastructure.Identity
{

    public class AuthService : IAuthService
    {
        private readonly UserManager<ApplicationUser> _userManager;

        private readonly SignInManager<ApplicationUser> _signInManager;

        private readonly JwtTokenGenerator _tokenGenerator;

        public AuthService(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            JwtTokenGenerator tokenGenerator)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _tokenGenerator = tokenGenerator;
        }

        public async Task<AuthResult> RegisterAsync(RegisterRequest request)
        {
            var email = request.Email.Trim();

            // Create new user
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                DisplayName = request.DisplayName.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            var createResult = await _userManager.CreateAsync(
                user,
                request.Password);

            if (!createResult.Succeeded)
            {
                return AuthResult.Failure(
                    createResult.Errors.Select(x => x.Description));
            }

            // Assign default User role
            var roleResult = await _userManager.AddToRoleAsync(
                user,
                AppRoles.User);

            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);

                return AuthResult.Failure(
                    roleResult.Errors.Select(x => x.Description));
            }

            return await GenerateAuthResponseAsync(user);
        }

        public async Task<AuthResult> LoginAsync(LoginRequest request)
        {
            var user = await _userManager.FindByEmailAsync(
                request.Email.Trim());

            if (user is null)
            {
                return AuthResult.Failure(
                    ["Invalid email or password."]);
            }

            var loginResult =
                await _signInManager.CheckPasswordSignInAsync(
                    user,
                    request.Password,
                    lockoutOnFailure: true);

            if (loginResult.IsLockedOut)
            {
                return AuthResult.Failure(
                    ["Account is temporarily locked."]);
            }

            if (!loginResult.Succeeded)
            {
                return AuthResult.Failure(
                    ["Invalid email or password."]);
            }

            return await GenerateAuthResponseAsync(user);
        }

        private async Task<AuthResult> GenerateAuthResponseAsync(
            ApplicationUser user)
        {
            var roles = await _userManager.GetRolesAsync(user);

            var (token, expiresAt) = _tokenGenerator.Generate(
                user,
                roles);

            var response = new AuthResponse
            {
                UserId = user.Id,
                DisplayName = user.DisplayName,
                Email = user.Email ?? string.Empty,
                AccessToken = token,
                ExpiresAtUtc = expiresAt,
                Roles = roles.ToList()
            };

            return AuthResult.Success(response);
        }
    }
}

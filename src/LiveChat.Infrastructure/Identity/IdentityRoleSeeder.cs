using LiveChat.Application.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LiveChat.Infrastructure.Identity
{
    public class IdentityRoleSeeder : IHostedService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;

        public IdentityRoleSeeder(
            IServiceScopeFactory scopeFactory,
            IConfiguration configuration)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();

            var roleManager = scope.ServiceProvider
                .GetRequiredService<RoleManager<IdentityRole<Guid>>>();

            var userManager = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            var roles = new[]
            {
                AppRoles.Admin,
                AppRoles.User
            };

            foreach (var role in roles)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (await roleManager.RoleExistsAsync(role))
                    continue;

                var result = await roleManager.CreateAsync(
                    new IdentityRole<Guid>(role));

                if (!result.Succeeded)
                {
                    var errors = string.Join(
                        ", ",
                        result.Errors.Select(x => x.Description));

                    throw new InvalidOperationException(
                        $"Failed to create role {role}: {errors}");
                }
            }

            var adminEmail =
                _configuration["AdminBootstrap:Email"];

            var adminPassword =
                _configuration["AdminBootstrap:Password"];

            var adminDisplayName =
                _configuration["AdminBootstrap:DisplayName"];

            if (string.IsNullOrWhiteSpace(adminEmail) ||
                string.IsNullOrWhiteSpace(adminPassword) ||
                string.IsNullOrWhiteSpace(adminDisplayName))
            {
                throw new InvalidOperationException(
                    "AdminBootstrap configuration is missing. " +
                    "Configure Email, Password and DisplayName.");
            }

            adminEmail = adminEmail.Trim();
            adminDisplayName = adminDisplayName.Trim();

            if (adminDisplayName.Length > 150)
            {
                throw new InvalidOperationException(
                    "Admin display name cannot exceed 150 characters.");
            }


            var admin = await userManager.FindByEmailAsync(adminEmail);

            var createdBySeeder = false;

            if (admin is null)
            {
                admin = new ApplicationUser
                {
                    UserName = adminEmail,
                    Email = adminEmail,
                    DisplayName = adminDisplayName,
                    CreatedAt = DateTime.UtcNow
                };

                var createResult = await userManager.CreateAsync(
                    admin,
                    adminPassword);

                if (!createResult.Succeeded)
                {
                    var errors = string.Join(
                        ", ",
                        createResult.Errors.Select(x => x.Description));

                    throw new InvalidOperationException(
                        $"Failed to create Admin account: {errors}");
                }

                createdBySeeder = true;
            }
            if (!await userManager.IsInRoleAsync(admin, AppRoles.Admin))
            {
                var roleResult = await userManager.AddToRoleAsync(
                    admin,
                    AppRoles.Admin);

                if (!roleResult.Succeeded)
                {
                    if (createdBySeeder)
                    {
                        await userManager.DeleteAsync(admin);
                    }

                    var errors = string.Join(
                        ", ",
                        roleResult.Errors.Select(x => x.Description));

                    throw new InvalidOperationException(
                        $"Failed to assign Admin role: {errors}");
                }
            }
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}

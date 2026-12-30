
using LiveChat.Application.Authentication.Interfaces;
using LiveChat.Application.ChatMessages.Interfaces;
using LiveChat.Application.ChatSessions.Interfaces;
using LiveChat.Application.ChatSettings.Interfaces;
using LiveChat.Infrastructure.Identity;
using LiveChat.Infrastructure.Persistence;
using LiveChat.Infrastructure.Security;
using LiveChat.Infrastructure.Services;
using LiveChat.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Text;

namespace LiveChat.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddPersistence(configuration).
           AddIdentity(configuration);

            services.AddScoped<IAuthService, AuthService>();

            services.AddScoped<IChatSettingsService, ChatSettingsService>();
            services.AddScoped<IChatMessageService, ChatMessageService>();

            services.AddScoped<IChatSessionAccessService, ChatSessionAccessService>();
            services.AddScoped<IChatSessionService, ChatSessionService>();
            services.AddScoped<IChatSessionClosureService, ChatSessionClosureService>();
            services.AddScoped<IChatSessionLifecycleService, ChatSessionLifecycleService>();
            services.AddScoped<IChatAttachmentService, ChatAttachmentService>();
            services.AddScoped<IChatAttachmentStorage, LocalChatAttachmentStorage>();
            return services;
        }

        private static IServiceCollection AddPersistence(
           this IServiceCollection services,
            IConfiguration configuration)
        {
            var connectionString =
                configuration.GetConnectionString("DefaultConnection");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "Database connection string is missing.");
            }

            services.AddDbContext<ApplicationDbContext>(options =>
            {
                options.UseSqlServer(connectionString);
            });

            return services;
        }

        private static IServiceCollection AddIdentity(
           this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = true;

                options.Password.RequiredLength = 8;
                options.Password.RequiredUniqueChars = 1;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.MaxFailedAccessAttempts = 4;
                options.Lockout.DefaultLockoutTimeSpan =
                    TimeSpan.FromMinutes(1);
            })
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();

            var jwtOptions = configuration
                .GetSection(JwtOptions.SectionName)
                .Get<JwtOptions>()
                ?? throw new InvalidOperationException(
                    "JWT configuration is missing.");

            if (string.IsNullOrWhiteSpace(jwtOptions.SecretKey) ||
                Encoding.UTF8.GetByteCount(jwtOptions.SecretKey) < 32)
            {
                throw new InvalidOperationException(
                    "JWT SecretKey must be at least 32 bytes.");
            }

            services.Configure<JwtOptions>(
                configuration.GetSection(JwtOptions.SectionName));

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme =
                    JwtBearerDefaults.AuthenticationScheme;

                options.DefaultChallengeScheme =
                    JwtBearerDefaults.AuthenticationScheme;

                options.DefaultScheme =
                    JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = jwtOptions.Issuer,

                        ValidateAudience = true,
                        ValidAudience = jwtOptions.Audience,

                        ValidateLifetime = true,

                        ValidateIssuerSigningKey = true,

                        IssuerSigningKey = new SymmetricSecurityKey(
                            Encoding.UTF8.GetBytes(jwtOptions.SecretKey)),

                        NameClaimType = JwtRegisteredClaimNames.Name,
                        RoleClaimType = "role",

                        ClockSkew = TimeSpan.FromSeconds(30)
                    };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request
                            .Query["access_token"]
                            .ToString();

                        var requestPath = context.HttpContext.Request.Path;

                        if (!string.IsNullOrEmpty(accessToken) &&
                            requestPath.StartsWithSegments("/hubs/chat"))
                        {
                            context.Token = accessToken;
                        }

                        return Task.CompletedTask;
                    }
                };
            });

            services.AddAuthorization();

            services.AddHostedService<IdentityRoleSeeder>();

            services.AddScoped<JwtTokenGenerator>();

            return services;
        }
    }
}

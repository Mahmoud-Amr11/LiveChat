
using LiveChat.Application.ChatSettings.DTOs;
using LiveChat.Application.ChatSettings.Interfaces;
using LiveChat.Domain.Entities;
using LiveChat.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LiveChat.Infrastructure.Services
{
    public class ChatSettingsService : IChatSettingsService
    {
        private readonly ApplicationDbContext _dbContext;

        public ChatSettingsService(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<ChatSettingsResponse> GetAsync(
            CancellationToken cancellationToken = default)
        {
            var settings = await GetSettingsEntityAsync(cancellationToken);

            return MapToResponse(settings);
        }

        public async Task<ChatSettingsResponse> UpdateAsync(
            UpdateChatSettingsRequest request,
            Guid adminId,
            CancellationToken cancellationToken = default)
        {
            if (request.MaxUserMessageLength < 1 ||
                request.MaxUserMessageLength > 4000)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(request.MaxUserMessageLength),
                    "Message length must be between 1 and 4000.");
            }

            if (request.MaxUserChatDurationMinutes < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(request.MaxUserChatDurationMinutes),
                    "Chat duration must be greater than zero.");
            }

            var settings = await GetSettingsEntityAsync(cancellationToken);

            settings.MaxUserMessageLength =
                request.MaxUserMessageLength;

            settings.MaxUserChatDurationMinutes =
                request.MaxUserChatDurationMinutes;

            settings.UpdatedAt = DateTime.UtcNow;
            settings.UpdatedByAdminId = adminId;

            await _dbContext.SaveChangesAsync(cancellationToken);

            return MapToResponse(settings);
        }

        private async Task<ChatSettings> GetSettingsEntityAsync(
            CancellationToken cancellationToken)
        {
            var settings = await _dbContext.ChatSettings
                .SingleOrDefaultAsync(
                    x => x.Id == 1,
                    cancellationToken);

            if (settings is null)
            {
                throw new InvalidOperationException(
                    "Chat settings were not found. " +
                    "Apply the database migration first.");
            }

            return settings;
        }

        private static ChatSettingsResponse MapToResponse(
            ChatSettings settings)
        {
            return new ChatSettingsResponse
            {
                MaxUserMessageLength =
                    settings.MaxUserMessageLength,

                MaxUserChatDurationMinutes =
                    settings.MaxUserChatDurationMinutes,

                UpdatedAtUtc = settings.UpdatedAt
            };
        }
    }
}

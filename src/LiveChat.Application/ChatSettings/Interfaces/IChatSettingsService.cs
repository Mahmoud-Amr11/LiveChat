using LiveChat.Application.ChatSettings.DTOs;

namespace LiveChat.Application.ChatSettings.Interfaces
{
    public interface IChatSettingsService
    {
        Task<ChatSettingsResponse> GetAsync(
            CancellationToken cancellationToken = default);

        Task<ChatSettingsResponse> UpdateAsync(
            UpdateChatSettingsRequest request,
            Guid adminId,
            CancellationToken cancellationToken = default);
    }
}

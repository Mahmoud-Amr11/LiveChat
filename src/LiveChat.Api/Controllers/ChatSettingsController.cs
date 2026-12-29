using LiveChat.Application.Authentication;
using LiveChat.Application.ChatSettings.DTOs;
using LiveChat.Application.ChatSettings.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace LiveChat.Api.Controllers
{
    [ApiController]
    [Route("api/chat-settings")]
    public class ChatSettingsController : ControllerBase
    {
        private readonly IChatSettingsService _chatSettingsService;

        public ChatSettingsController(
            IChatSettingsService chatSettingsService)
        {
            _chatSettingsService = chatSettingsService;
        }


        [HttpGet]
        [Authorize]
        [ProducesResponseType(typeof(ChatSettingsResponse), StatusCodes.Status200OK)]
        public async Task<ActionResult<ChatSettingsResponse>> Get(
            CancellationToken cancellationToken)
        {
            var settings = await _chatSettingsService.GetAsync(
                cancellationToken);

            return Ok(settings);
        }


        [HttpPut]
        [Authorize(Roles = AppRoles.Admin)]
        [ProducesResponseType(typeof(ChatSettingsResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<ActionResult<ChatSettingsResponse>> Update(
            [FromBody] UpdateChatSettingsRequest request,
            CancellationToken cancellationToken)
        {

            var adminIdValue = User.FindFirstValue(
                JwtRegisteredClaimNames.Sub);

            if (!Guid.TryParse(adminIdValue, out var adminId))
            {
                return Unauthorized();
            }

            var updatedSettings =
                await _chatSettingsService.UpdateAsync(
                    request,
                    adminId,
                    cancellationToken);

            return Ok(updatedSettings);
        }
    }
}
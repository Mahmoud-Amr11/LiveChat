using LiveChat.Application.Authentication;
using LiveChat.Application.ChatMessages.Interfaces;
using LiveChat.Application.ChatSessions.Interfaces;
using LiveChat.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace LiveChat.Api.Hubs
{
    [Authorize]
    public class ChatHub : Hub
    {
        private readonly IChatSessionAccessService _accessService;
        private readonly IChatMessageService _messageService;

        public ChatHub(
            IChatSessionAccessService accessService,
            IChatMessageService messageService)
        {
            _accessService = accessService;
            _messageService = messageService;
        }


        public async Task JoinChatSession(Guid chatSessionId)
        {
            var sender = GetCurrentSender();

            var canAccess = await _accessService.CanAccessAsync(
                chatSessionId,
                sender.UserId,
                sender.SenderType == SenderType.Admin,
                Context.ConnectionAborted);

            if (!canAccess)
            {
                throw new HubException(
                    "You are not allowed to access this chat session.");
            }

            await Groups.AddToGroupAsync(
                Context.ConnectionId,
                GetGroupName(chatSessionId),
                Context.ConnectionAborted);
        }

        public async Task LeaveChatSession(Guid chatSessionId)
        {
            await Groups.RemoveFromGroupAsync(
                Context.ConnectionId,
                GetGroupName(chatSessionId),
                Context.ConnectionAborted);
        }

        public async Task SendTextMessage(
            Guid chatSessionId,
            string content)
        {
            var sender = GetCurrentSender();

            var canAccess = await _accessService.CanAccessAsync(
                chatSessionId,
                sender.UserId,
                sender.SenderType == SenderType.Admin,
                Context.ConnectionAborted);

            if (!canAccess)
            {
                throw new HubException(
                    "You are not allowed to send messages in this chat.");
            }

            try
            {
                var message = await _messageService.SendTextMessageAsync(
                    chatSessionId,
                    sender.UserId,
                    sender.SenderType,
                    content,
                    Context.ConnectionAborted);

                await Clients.Group(GetGroupName(chatSessionId))
                    .SendAsync(
                        "ReceiveMessage",
                        message,
                        Context.ConnectionAborted);
            }
            catch (ArgumentException ex)
            {
                throw new HubException(ex.Message);
            }
            catch (UnauthorizedAccessException)
            {
                throw new HubException(
                    "You are not allowed to send messages in this chat.");
            }
            catch (KeyNotFoundException)
            {
                throw new HubException(
                    "Chat session was not found.");
            }
            catch (InvalidOperationException ex)
            {
                throw new HubException(ex.Message);
            }
        }

        private (Guid UserId, SenderType SenderType) GetCurrentSender()
        {
            var user = Context.User;

            if (user?.Identity?.IsAuthenticated != true)
            {
                throw new HubException("Authentication is required.");
            }

            var subject = user.FindFirstValue(
                JwtRegisteredClaimNames.Sub);

            if (!Guid.TryParse(subject, out var userId))
            {
                throw new HubException("Invalid user identity.");
            }

            if (user.IsInRole(AppRoles.Admin))
            {
                return (userId, SenderType.Admin);
            }

            if (user.IsInRole(AppRoles.User))
            {
                return (userId, SenderType.User);
            }

            throw new HubException("Unsupported account role.");
        }

        private static string GetGroupName(Guid chatSessionId)
        {
            return $"chat:{chatSessionId}";
        }
    }
}

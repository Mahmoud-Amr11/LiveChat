
using LiveChat.Api.Presence;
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
        public const string AdminsGroupName = "admins";

        private const string JoinedSessionKeyPrefix =
            "LiveChat.JoinedSession:";

        private readonly IChatSessionAccessService _accessService;
        private readonly IChatMessageService _messageService;
        private readonly IOnlineUsersTracker _onlineUsersTracker;

        public ChatHub(
            IChatSessionAccessService accessService,
            IChatMessageService messageService,
            IOnlineUsersTracker onlineUsersTracker)
        {
            _accessService = accessService;
            _messageService = messageService;
            _onlineUsersTracker = onlineUsersTracker;
        }

        public static string GetSessionGroupName(Guid chatSessionId)
        {
            return $"chat:{chatSessionId}";
        }

        public override async Task OnConnectedAsync()
        {
            var user = Context.User;

            if (user?.IsInRole(AppRoles.Admin) == true)
            {
                await Groups.AddToGroupAsync(
                    Context.ConnectionId,
                    AdminsGroupName,
                    Context.ConnectionAborted);

                // Send the current online users to this Admin.
                await Clients.Caller.SendAsync(
                    "OnlineUsersSnapshot",
                    _onlineUsersTracker.GetOnlineUsers(),
                    Context.ConnectionAborted);
            }
            else if (user?.IsInRole(AppRoles.User) == true)
            {
                var sender = GetCurrentSender();

                var displayName = user.FindFirstValue(
                    JwtRegisteredClaimNames.Name) ?? "User";

                var email = user.FindFirstValue(
                    JwtRegisteredClaimNames.Email) ?? string.Empty;

                var result = _onlineUsersTracker.AddConnection(
                    sender.UserId,
                    Context.ConnectionId,
                    displayName,
                    email);

                // Notify Admins only on the first active connection.
                if (result.BecameOnline)
                {
                    await Clients.Group(AdminsGroupName).SendAsync(
                        "UserOnline",
                        result.User,
                        Context.ConnectionAborted);
                }
            }

            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            if (Context.User?.IsInRole(AppRoles.User) == true)
            {
                var sender = GetCurrentSender();

                var becameOffline = _onlineUsersTracker.RemoveConnection(
                    sender.UserId,
                    Context.ConnectionId);

                // Notify Admins only after the last tab disconnects.
                if (becameOffline)
                {
                    await Clients.Group(AdminsGroupName).SendAsync(
                        "UserOffline",
                        sender.UserId);
                }
            }

            await base.OnDisconnectedAsync(exception);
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
                GetSessionGroupName(chatSessionId),
                Context.ConnectionAborted);

            Context.Items[GetJoinedSessionKey(chatSessionId)] = true;
        }

        public async Task LeaveChatSession(Guid chatSessionId)
        {
            if (!HasJoinedChatSession(chatSessionId))
                return;

            await Groups.RemoveFromGroupAsync(
                Context.ConnectionId,
                GetSessionGroupName(chatSessionId),
                Context.ConnectionAborted);

            Context.Items.Remove(
                GetJoinedSessionKey(chatSessionId));
        }

        public async Task SendTextMessage(
            Guid chatSessionId,
            string content)
        {
            if (!HasJoinedChatSession(chatSessionId))
            {
                throw new HubException(
                    "You must join the chat session before sending messages.");
            }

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

                await Clients.Group(GetSessionGroupName(chatSessionId))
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
                throw new HubException("Chat session was not found.");
            }
            catch (InvalidOperationException ex)
            {
                throw new HubException(ex.Message);
            }
        }

        private bool HasJoinedChatSession(Guid chatSessionId)
        {
            return Context.Items.ContainsKey(
                GetJoinedSessionKey(chatSessionId));
        }

        private static string GetJoinedSessionKey(Guid chatSessionId)
        {
            return $"{JoinedSessionKeyPrefix}{chatSessionId:D}";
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
    }
}

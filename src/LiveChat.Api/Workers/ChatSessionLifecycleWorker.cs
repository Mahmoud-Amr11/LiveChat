
using LiveChat.Api.Hubs;
using LiveChat.Application.ChatSessions.DTOs;
using LiveChat.Application.ChatSessions.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace LiveChat.Api.Workers
{
    public sealed class ChatSessionLifecycleWorker : BackgroundService
    {
        private static readonly TimeSpan PollingInterval =
            TimeSpan.FromSeconds(5);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IHubContext<ChatHub> _hubContext;
        private readonly ILogger<ChatSessionLifecycleWorker> _logger;

        public ChatSessionLifecycleWorker(
            IServiceScopeFactory scopeFactory,
            IHubContext<ChatHub> hubContext,
            ILogger<ChatSessionLifecycleWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _hubContext = hubContext;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(PollingInterval);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessDueSessionsAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Error processing chat session lifecycle.");
                }

                try
                {
                    if (!await timer.WaitForNextTickAsync(stoppingToken))
                    {
                        break;
                    }
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        private async Task ProcessDueSessionsAsync(
            CancellationToken cancellationToken)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();

            var lifecycleService = scope.ServiceProvider
                .GetRequiredService<IChatSessionLifecycleService>();

            var events = await lifecycleService.ProcessDueSessionsAsync(
                cancellationToken);

            foreach (var lifecycleEvent in events)
            {
                cancellationToken.ThrowIfCancellationRequested();

                await PublishLifecycleEventAsync(
                    lifecycleEvent,
                    cancellationToken);
            }
        }

        private async Task PublishLifecycleEventAsync(
            ChatSessionLifecycleEvent lifecycleEvent,
            CancellationToken cancellationToken)
        {
            var sessionGroup = ChatHub.GetSessionGroupName(
                lifecycleEvent.Session.Id);

            if (lifecycleEvent.SystemMessage is not null)
            {
                await SendSafelyAsync(
                    sessionGroup,
                    "ReceiveMessage",
                    lifecycleEvent.SystemMessage,
                    cancellationToken);
            }

            await SendSafelyAsync(
                sessionGroup,
                "ChatSessionUpdated",
                lifecycleEvent.Session,
                cancellationToken);

            await SendSafelyAsync(
                ChatHub.AdminsGroupName,
                "ChatSessionUpdated",
                lifecycleEvent.Session,
                cancellationToken);
        }

        private async Task SendSafelyAsync<T>(
            string groupName,
            string eventName,
            T payload,
            CancellationToken cancellationToken)
        {
            try
            {
                await _hubContext.Clients
                    .Group(groupName)
                    .SendAsync(
                        eventName,
                        payload,
                        cancellationToken);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to publish {EventName} to {GroupName}.",
                    eventName,
                    groupName);
            }
        }
    }
}

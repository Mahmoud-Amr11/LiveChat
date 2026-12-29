namespace LiveChat.Application.ChatMessages.DTOs
{
    public sealed record MessagesSeenResponse(
       Guid ChatSessionId,
       IReadOnlyCollection<Guid> MessageIds,
       DateTime? SeenAtUtc
   );
}

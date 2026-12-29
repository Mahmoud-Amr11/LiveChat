namespace LiveChat.Api.Presence
{
    public sealed record OnlineUserPresence(
       Guid UserId,
       string DisplayName,
       string Email,
       DateTime ConnectedAtUtc);
}

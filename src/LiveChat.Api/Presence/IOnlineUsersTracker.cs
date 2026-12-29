namespace LiveChat.Api.Presence
{
    public interface IOnlineUsersTracker
    {
        (bool BecameOnline, OnlineUserPresence User) AddConnection(
            Guid userId,
            string connectionId,
            string displayName,
            string email);

        bool RemoveConnection(
            Guid userId,
            string connectionId);

        IReadOnlyCollection<OnlineUserPresence> GetOnlineUsers();
    }
}

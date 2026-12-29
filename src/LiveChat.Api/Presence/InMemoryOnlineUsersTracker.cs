namespace LiveChat.Api.Presence
{
    public sealed class InMemoryOnlineUsersTracker
        : IOnlineUsersTracker
    {
        private readonly object _lock = new();

        private readonly Dictionary<Guid, UserConnections> _users = new();

        public (bool BecameOnline, OnlineUserPresence User) AddConnection(
            Guid userId,
            string connectionId,
            string displayName,
            string email)
        {
            lock (_lock)
            {
                if (_users.TryGetValue(userId, out var existing))
                {
                    existing.ConnectionIds.Add(connectionId);

                    return (false, existing.Presence);
                }

                var presence = new OnlineUserPresence(
                    userId,
                    displayName,
                    email,
                    DateTime.UtcNow);

                var userConnections = new UserConnections(presence);
                userConnections.ConnectionIds.Add(connectionId);

                _users.Add(userId, userConnections);

                return (true, presence);
            }
        }

        public bool RemoveConnection(
            Guid userId,
            string connectionId)
        {
            lock (_lock)
            {
                if (!_users.TryGetValue(userId, out var user))
                {
                    return false;
                }

                user.ConnectionIds.Remove(connectionId);

                // The user remains online while another tab is connected.
                if (user.ConnectionIds.Count > 0)
                {
                    return false;
                }

                _users.Remove(userId);

                return true;
            }
        }

        public IReadOnlyCollection<OnlineUserPresence> GetOnlineUsers()
        {
            lock (_lock)
            {
                return _users.Values
                    .Select(x => x.Presence)
                    .OrderBy(x => x.DisplayName)
                    .ToArray();
            }
        }

        private sealed class UserConnections
        {
            public OnlineUserPresence Presence { get; }

            public HashSet<string> ConnectionIds { get; } = new();

            public UserConnections(OnlineUserPresence presence)
            {
                Presence = presence;
            }
        }
    }
}
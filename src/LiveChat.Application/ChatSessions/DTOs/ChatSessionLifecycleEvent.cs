
using LiveChat.Application.ChatMessages.DTOs;

namespace LiveChat.Application.ChatSessions.DTOs
{
    public sealed record ChatSessionLifecycleEvent(
        ChatSessionResponse Session,
        ChatMessageResponse? SystemMessage);
}

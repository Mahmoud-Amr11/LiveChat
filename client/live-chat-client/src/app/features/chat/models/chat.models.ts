
export interface ChatSession {
    id: string;
    userId: string;
    userDisplayName: string;
    userEmail: string;

    assignedAdminId: string | null;
    assignedAdminDisplayName: string | null;

    status: 'WaitingForAdmin' | 'Active' | 'Closed' | 'Expired';

    createdAtUtc: string;
    lastActivityAtUtc: string;
    expiresAtUtc: string;

    closedAtUtc: string | null;
    closeReason: string | null;

    lastAdminMessageAtUtc: string | null;
    lastUserMessageAtUtc: string | null;
}

export interface ChatMessage {
    id: string;
    chatSessionId: string;
    senderUserId: string | null;

    senderType: 'User' | 'Admin' | 'System';
    messageType: 'Text' | 'Attachment' | 'System';

    content: string;

    sentAtUtc: string;
    seenAtUtc: string | null;
    deliveryStatus: string;
}

export interface ChatSettings {
    maxUserMessageLength: number;
    maxUserChatDurationMinutes: number;
    updatedAtUtc: string;
}
export interface OnlineUserPresence {
    userId: string;
    displayName: string;
    email: string;
    connectedAtUtc: string;
}

export interface MessagesSeenEvent {
    chatSessionId: string;
    messageIds: string[];
    seenAtUtc: string | null;
}
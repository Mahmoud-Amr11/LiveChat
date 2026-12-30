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

export interface ChatAttachment {
    id: string;
    attachmentType: 'Image' | 'Document' | 'Voice';
    originalFileName: string;
    contentType: string;
    sizeInBytes: number;
    uploadedAtUtc: string;
    durationSeconds: number | null;
}

export enum AttachmentUploadType {
    Image = 1,
    Document = 2,
    Voice = 3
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
    attachments: ChatAttachment[];
}

export interface ChatSettings {
    maxUserMessageLength: number;
    maxUserChatDurationMinutes: number;
    updatedAtUtc: string;
}

export interface UpdateChatSettingsRequest {
    maxUserMessageLength: number;
    maxUserChatDurationMinutes: number;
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
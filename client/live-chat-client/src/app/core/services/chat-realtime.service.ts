
import { Injectable, inject } from '@angular/core';

import {
    HubConnection,
    HubConnectionBuilder,
    HubConnectionState
} from '@microsoft/signalr';

import {
    BehaviorSubject,
    Subject
} from 'rxjs';

import { API_BASE_URL } from '../config/api.config';
import { TokenStorageService } from './token-storage.service';

import {
    ChatMessage,
    ChatSession,
    OnlineUserPresence,
    MessagesSeenEvent
} from '../../features/chat/models/chat.models';

@Injectable({
    providedIn: 'root'
})
export class ChatRealtimeService {
    private readonly tokenStorage = inject(TokenStorageService);

    private connection: HubConnection | null = null;
    private startPromise: Promise<void> | null = null;

    private readonly joinedSessions = new Set<string>();

    private readonly messageSubject = new Subject<ChatMessage>();
    private readonly sessionCreatedSubject = new Subject<ChatSession>();
    private readonly sessionUpdatedSubject = new Subject<ChatSession>();
    private readonly messagesSeenSubject = new Subject<MessagesSeenEvent>();

    private readonly onlineUsersSubject =
        new BehaviorSubject<OnlineUserPresence[]>([]);

    readonly messages$ = this.messageSubject.asObservable();

    readonly sessionCreated$ =
        this.sessionCreatedSubject.asObservable();

    readonly sessionUpdated$ =
        this.sessionUpdatedSubject.asObservable();

    readonly messagesSeen$ =
        this.messagesSeenSubject.asObservable();

    readonly onlineUsers$ =
        this.onlineUsersSubject.asObservable();

    async connect(): Promise<void> {
        if (!this.tokenStorage.hasToken()) {
            throw new Error('Authentication is required.');
        }

        this.createConnection();

        if (!this.connection) {
            throw new Error('SignalR connection could not be created.');
        }

        if (this.connection.state === HubConnectionState.Connected) {
            return;
        }

        if (this.startPromise) {
            return this.startPromise;
        }

        if (this.connection.state === HubConnectionState.Reconnecting) {
            return;
        }

        if (this.connection.state !== HubConnectionState.Disconnected) {
            throw new Error(
                `Cannot start SignalR while state is ${this.connection.state}.`
            );
        }

        this.startPromise = this.connection.start()
            .finally(() => {
                this.startPromise = null;
            });

        return this.startPromise;
    }

    async joinSession(sessionId: string): Promise<void> {
        await this.connect();

        if (
            !this.connection ||
            this.connection.state !== HubConnectionState.Connected
        ) {
            throw new Error('SignalR is not connected.');
        }

        // Always confirm the join with the server.
        // Do not rely only on the local joinedSessions Set.
        await this.connection.invoke(
            'JoinChatSession',
            sessionId
        );

        this.joinedSessions.add(sessionId);
    }

    async leaveSession(sessionId: string): Promise<void> {
        if (
            !this.connection ||
            this.connection.state !== HubConnectionState.Connected
        ) {
            this.joinedSessions.delete(sessionId);
            return;
        }

        await this.connection.invoke(
            'LeaveChatSession',
            sessionId
        );

        this.joinedSessions.delete(sessionId);
    }

    async sendTextMessage(
        sessionId: string,
        content: string
    ): Promise<void> {
        // Make sure the server has registered this connection
        // in the session before sending.
        await this.joinSession(sessionId);

        const connection = this.connection;

        if (
            !connection ||
            connection.state !== HubConnectionState.Connected
        ) {
            throw new Error('SignalR is not connected.');
        }

        await connection.invoke(
            'SendTextMessage',
            sessionId,
            content
        );
    }

    // Mark received messages as seen.
    async markMessagesSeen(
        sessionId: string,
        messageIds: string[]
    ): Promise<MessagesSeenEvent> {
        const ids = [...new Set(messageIds)];

        if (ids.length === 0) {
            return {
                chatSessionId: sessionId,
                messageIds: [],
                seenAtUtc: null
            };
        }

        // Ensure this connection has joined the chat session.
        await this.joinSession(sessionId);

        const connection = this.connection;

        if (
            !connection ||
            connection.state !== HubConnectionState.Connected
        ) {
            throw new Error('SignalR is not connected.');
        }

        return connection.invoke<MessagesSeenEvent>(
            'MarkMessagesSeen',
            sessionId,
            ids
        );
    }

    async stop(): Promise<void> {
        this.joinedSessions.clear();

        if (this.connection) {
            await this.connection.stop();
            this.connection = null;
        }

        this.onlineUsersSubject.next([]);
    }

    private createConnection(): void {
        if (this.connection) {
            return;
        }

        const hubUrl = `${new URL(API_BASE_URL).origin}/hubs/chat`;

        this.connection = new HubConnectionBuilder()
            .withUrl(hubUrl, {
                accessTokenFactory: () =>
                    this.tokenStorage.getAccessToken() ?? ''
            })
            .withAutomaticReconnect()
            .build();

        // Chat messages.
        this.connection.on(
            'ReceiveMessage',
            (message: ChatMessage) => {
                this.messageSubject.next(message);
            }
        );

        // Messages seen notification.
        this.connection.on(
            'MessagesSeen',
            (event: MessagesSeenEvent) => {
                this.messagesSeenSubject.next(event);
            }
        );

        // New chat session.
        this.connection.on(
            'ChatSessionCreated',
            (session: ChatSession) => {
                this.sessionCreatedSubject.next(session);
            }
        );

        // Updated chat session.
        this.connection.on(
            'ChatSessionUpdated',
            (session: ChatSession) => {
                this.sessionUpdatedSubject.next(session);
            }
        );

        // Initial snapshot received by Admin.
        this.connection.on(
            'OnlineUsersSnapshot',
            (users: OnlineUserPresence[]) => {
                this.onlineUsersSubject.next(users ?? []);
            }
        );

        // A User became online.
        this.connection.on(
            'UserOnline',
            (user: OnlineUserPresence) => {
                this.addOnlineUser(user);
            }
        );

        // A User became offline.
        this.connection.on(
            'UserOffline',
            (userId: string) => {
                this.removeOnlineUser(userId);
            }
        );

        this.connection.onreconnected(async () => {
            if (!this.connection) {
                return;
            }

            // Restore chat groups after reconnect.
            for (const sessionId of this.joinedSessions) {
                try {
                    await this.connection.invoke(
                        'JoinChatSession',
                        sessionId
                    );
                } catch (error) {
                    console.error(
                        `Failed to rejoin chat ${sessionId}:`,
                        error
                    );
                }
            }

            // The server automatically restores Admins group
            // and sends a fresh OnlineUsersSnapshot on reconnect.
        });
    }

    private addOnlineUser(user: OnlineUserPresence): void {
        this.onlineUsersSubject.next(
            this.upsertOnlineUser(
                this.onlineUsersSubject.value,
                user
            )
        );
    }

    private upsertOnlineUser(
        current: OnlineUserPresence[],
        user: OnlineUserPresence
    ): OnlineUserPresence[] {
        const exists = current.some(
            item => item.userId.toLowerCase() === user.userId.toLowerCase()
        );

        if (exists) {
            return current.map(item =>
                item.userId.toLowerCase() === user.userId.toLowerCase()
                    ? user
                    : item
            );
        }

        return [...current, user].sort(
            (a, b) => a.displayName.localeCompare(b.displayName)
        );
    }

    private removeOnlineUser(userId: string): void {
        this.onlineUsersSubject.next(
            this.onlineUsersSubject.value.filter(
                user =>
                    user.userId.toLowerCase() !== userId.toLowerCase()
            )
        );
    }
}

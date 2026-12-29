
import { Injectable, inject } from '@angular/core';

import {
    HubConnection,
    HubConnectionBuilder,
    HubConnectionState
} from '@microsoft/signalr';

import { Subject } from 'rxjs';

import { API_BASE_URL } from '../config/api.config';
import { TokenStorageService } from './token-storage.service';

import {
    ChatMessage,
    ChatSession
} from '../../features/admin/models/chat-session.models';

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

    readonly messages$ = this.messageSubject.asObservable();
    readonly sessionCreated$ = this.sessionCreatedSubject.asObservable();
    readonly sessionUpdated$ = this.sessionUpdatedSubject.asObservable();

    async connect(): Promise<void> {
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
            throw new Error('SignalR is reconnecting. Please try again.');
        }

        if (this.connection.state === HubConnectionState.Disconnected) {
            this.startPromise = this.connection.start()
                .finally(() => {
                    this.startPromise = null;
                });

            return this.startPromise;
        }
    }

    async joinSession(sessionId: string): Promise<void> {
        await this.connect();

        if (!this.connection ||
            this.connection.state !== HubConnectionState.Connected) {
            throw new Error('SignalR is not connected.');
        }

        if (this.joinedSessions.has(sessionId)) {
            return;
        }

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
        if (
            !this.connection ||
            this.connection.state !== HubConnectionState.Connected
        ) {
            throw new Error('SignalR is not connected.');
        }

        if (!this.joinedSessions.has(sessionId)) {
            throw new Error('Join the chat before sending a message.');
        }

        await this.connection.invoke(
            'SendTextMessage',
            sessionId,
            content
        );
    }

    async stop(): Promise<void> {
        this.joinedSessions.clear();

        if (this.connection) {
            await this.connection.stop();
            this.connection = null;
        }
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

        this.connection.on(
            'ReceiveMessage',
            (message: ChatMessage) => {
                this.messageSubject.next(message);
            }
        );

        this.connection.on(
            'ChatSessionCreated',
            (session: ChatSession) => {
                this.sessionCreatedSubject.next(session);
            }
        );

        this.connection.on(
            'ChatSessionUpdated',
            (session: ChatSession) => {
                this.sessionUpdatedSubject.next(session);
            }
        );

        this.connection.onreconnected(async () => {
            if (!this.connection) {
                return;
            }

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
        });
    }
}

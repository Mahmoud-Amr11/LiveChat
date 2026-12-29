
import {
    Component,
    DestroyRef,
    OnDestroy,
    OnInit,
    computed,
    inject,
    signal
} from '@angular/core';

import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';

import { firstValueFrom } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

import { TokenStorageService } from '../../../../core/services/token-storage.service';
import { ChatRealtimeService } from '../../../../core/services/chat-realtime.service';

import { ChatApiService } from '../../data-access/chat-api.service';

import {
    ChatSession,
    ChatMessage,
    ChatSettings
} from '../../models/chat.models';

@Component({
    selector: 'app-user-chat',
    standalone: true,
    imports: [CommonModule],
    templateUrl: './user-chat.html',
    styleUrl: './user-chat.scss'
})
export class UserChat implements OnInit, OnDestroy {

    private readonly api = inject(ChatApiService);
    private readonly realtime = inject(ChatRealtimeService);
    private readonly tokenStorage = inject(TokenStorageService);
    private readonly router = inject(Router);
    private readonly destroyRef = inject(DestroyRef);

    readonly auth = this.tokenStorage.getAuth();
    readonly userId = this.auth?.userId ?? '';

    readonly session = signal<ChatSession | null>(null);
    readonly messages = signal<ChatMessage[]>([]);
    readonly settings = signal<ChatSettings | null>(null);

    readonly messageText = signal('');

    readonly loading = signal(true);
    readonly openingChat = signal(false);
    readonly sending = signal(false);

    readonly errorMessage = signal<string | null>(null);

    readonly maxMessageLength = computed(
        () => this.settings()?.maxUserMessageLength ?? 1000
    );

    readonly remainingCharacters = computed(
        () => this.maxMessageLength() - this.messageText().length
    );

    readonly isWaitingForAdmin = computed(
        () => this.session()?.status === 'WaitingForAdmin'
    );

    readonly isActive = computed(
        () => this.session()?.status === 'Active'
    );

    ngOnInit(): void {

        this.realtime.messages$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(message => {

                if (
                    this.session()?.id !== message.chatSessionId
                ) {
                    return;
                }

                this.appendMessage(message);
            });

        this.realtime.sessionUpdated$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(updatedSession => {

                if (this.session()?.id !== updatedSession.id) {
                    return;
                }

                this.session.set(updatedSession);
            });

        this.loadSettings();
        this.loadCurrentSession();
    }

    // Load chat settings.
    private loadSettings(): void {

        this.api.getSettings().subscribe({
            next: settings => {
                if (settings.maxUserMessageLength > 0) {
                    this.settings.set(settings);
                }
            },
            error: error => {
                console.error(
                    'Failed to load chat settings:',
                    error
                );
            }
        });
    }

    // Check whether the user already has an open session.
    private loadCurrentSession(): void {

        this.loading.set(true);
        this.errorMessage.set(null);

        this.api.getMySession().subscribe({

            next: session => {

                if (!session) {
                    this.session.set(null);
                    this.loading.set(false);
                    return;
                }

                void this.activateSession(session);
            },

            error: (error: HttpErrorResponse) => {

                this.errorMessage.set(
                    this.getErrorMessage(error)
                );

                this.loading.set(false);
            }

        });
    }

    // Open a new chat.
    async startChat(): Promise<void> {

        if (this.openingChat()) {
            return;
        }

        this.openingChat.set(true);
        this.errorMessage.set(null);

        try {

            const session = await firstValueFrom(
                this.api.openSession()
            );

            await this.activateSession(session);

        } catch (error) {

            console.error('Failed to start chat:', error);

            this.errorMessage.set(
                this.getErrorMessage(error)
            );

        } finally {

            this.openingChat.set(false);

        }
    }

    // Connect to SignalR and load message history.
    private async activateSession(
        session: ChatSession
    ): Promise<void> {

        this.session.set(session);
        this.messages.set([]);

        try {

            // Join the chat group first.
            await this.realtime.joinSession(session.id);

            // Then load message history.
            const history = await firstValueFrom(
                this.api.getMessages(session.id)
            );

            this.messages.update(currentMessages => {

                const byId = new Map<string, ChatMessage>();

                for (const message of history) {
                    byId.set(message.id, message);
                }

                for (const message of currentMessages) {
                    byId.set(message.id, message);
                }

                return Array.from(byId.values()).sort(
                    (a, b) =>
                        new Date(a.sentAtUtc).getTime() -
                        new Date(b.sentAtUtc).getTime()
                );
            });

        } catch (error) {

            console.error('Failed to initialize chat:', error);

            this.errorMessage.set(
                this.getErrorMessage(error)
            );

        } finally {

            this.loading.set(false);

        }
    }

    // Update message input.
    onMessageInput(event: Event): void {

        const input = event.target as HTMLTextAreaElement;

        this.messageText.set(
            input.value.slice(0, this.maxMessageLength())
        );
    }

    // Enter sends, Shift + Enter creates a new line.
    onMessageKeydown(event: KeyboardEvent): void {

        if (event.key !== 'Enter' || event.shiftKey) {
            return;
        }

        event.preventDefault();

        void this.sendMessage();
    }

    // Send text through SignalR.
    async sendMessage(): Promise<void> {

        const session = this.session();
        const content = this.messageText().trim();

        if (!session || !content || this.sending()) {
            return;
        }

        if (content.length > this.maxMessageLength()) {

            this.errorMessage.set(
                `Message cannot exceed ${this.maxMessageLength()} characters.`
            );

            return;
        }

        this.sending.set(true);
        this.errorMessage.set(null);

        try {

            await this.realtime.sendTextMessage(
                session.id,
                content
            );

            // The message will be added through ReceiveMessage.
            this.messageText.set('');

        } catch (error) {

            console.error('Failed to send message:', error);

            this.errorMessage.set(
                this.getErrorMessage(error)
            );

        } finally {

            this.sending.set(false);

        }
    }

    isMyMessage(message: ChatMessage): boolean {

        return message.senderType === 'User' &&
            message.senderUserId === this.userId;
    }

    isSystemMessage(message: ChatMessage): boolean {

        return message.senderType === 'System' ||
            message.messageType === 'System';
    }

    formatTime(value: string): string {

        const date = new Date(value);

        if (Number.isNaN(date.getTime())) {
            return '';
        }

        return date.toLocaleTimeString([], {
            hour: '2-digit',
            minute: '2-digit'
        });
    }

    formatExpiry(value: string): string {

        const date = new Date(value);

        if (Number.isNaN(date.getTime())) {
            return '';
        }

        return date.toLocaleString();
    }

    logout(): void {

        void this.realtime.stop();

        this.tokenStorage.clear();

        this.router.navigateByUrl(
            '/auth/login',
            { replaceUrl: true }
        );
    }

    ngOnDestroy(): void {

        const sessionId = this.session()?.id;

        if (sessionId) {
            void this.realtime.leaveSession(sessionId);
        }
    }

    // Add live messages without duplicates.
    private appendMessage(message: ChatMessage): void {

        this.messages.update(current => {

            if (current.some(item => item.id === message.id)) {
                return current;
            }

            return [...current, message].sort(
                (a, b) =>
                    new Date(a.sentAtUtc).getTime() -
                    new Date(b.sentAtUtc).getTime()
            );
        });
    }

    // Handle API and SignalR errors.
    private getErrorMessage(error: unknown): string {

        if (error instanceof HttpErrorResponse) {

            const errors =
                error.error?.errors ??
                error.error?.Errors;

            if (Array.isArray(errors)) {
                return errors.join(' ');
            }

            if (error.status === 0) {
                return 'Cannot connect to the server.';
            }

            if (error.status === 401) {
                return 'Your session has expired. Please login again.';
            }

            if (error.status === 403) {
                return 'You are not authorized to access this chat.';
            }

            if (error.status === 409) {
                return 'This chat session is no longer available.';
            }

            return 'Something went wrong. Please try again.';
        }

        return error instanceof Error
            ? error.message
            : 'An unexpected error occurred.';
    }
}

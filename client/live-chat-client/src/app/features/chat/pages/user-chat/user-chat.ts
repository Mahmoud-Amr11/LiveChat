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
    ChatSettings,
    MessagesSeenEvent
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

    private readonly pendingSeenMessageIds = new Set<string>();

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

    readonly isClosed = computed(() => {
        const status = this.session()?.status;

        return status === 'Closed' || status === 'Expired';
    });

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

                if (
                    message.senderType === 'Admin' &&
                    !this.isClosed()
                ) {
                    void this.markIncomingMessagesAsSeen([message]);
                }
            });

        this.realtime.messagesSeen$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(event => {

                if (this.session()?.id !== event.chatSessionId) {
                    return;
                }

                this.applyMessagesSeen(event);
            });

        this.realtime.sessionUpdated$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(updatedSession => {

                if (this.session()?.id !== updatedSession.id) {
                    return;
                }

                this.session.set(updatedSession);

                if (
                    updatedSession.status === 'Closed' ||
                    updatedSession.status === 'Expired'
                ) {
                    this.messageText.set('');

                    void this.realtime
                        .leaveSession(updatedSession.id)
                        .catch(error => {
                            console.error(
                                'Failed to leave closed chat session:',
                                error
                            );
                        });
                }
            });

        this.loadSettings();
        this.loadCurrentSession();
    }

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

    private async activateSession(
        session: ChatSession
    ): Promise<void> {

        this.session.set(session);
        this.messages.set([]);
        this.pendingSeenMessageIds.clear();

        try {

            const sessionIsClosed =
                session.status === 'Closed' ||
                session.status === 'Expired';

            if (!sessionIsClosed) {
                await this.realtime.joinSession(session.id);
            }

            const history = await firstValueFrom(
                this.api.getMessages(session.id)
            );

            const byId = new Map<string, ChatMessage>();

            for (const message of history) {
                byId.set(message.id, message);
            }

            for (const liveMessage of this.messages()) {

                const existing = byId.get(liveMessage.id);

                if (!existing) {
                    byId.set(liveMessage.id, liveMessage);
                    continue;
                }

                const seenAtUtc =
                    existing.seenAtUtc ?? liveMessage.seenAtUtc;

                byId.set(liveMessage.id, {
                    ...existing,
                    ...liveMessage,
                    seenAtUtc,
                    deliveryStatus: seenAtUtc
                        ? 'Seen'
                        : liveMessage.deliveryStatus || existing.deliveryStatus
                });
            }

            const sortedMessages = Array.from(byId.values())
                .sort(
                    (a, b) =>
                        new Date(a.sentAtUtc).getTime() -
                        new Date(b.sentAtUtc).getTime()
                );

            this.messages.set(sortedMessages);

            if (!this.isClosed()) {
                await this.markIncomingMessagesAsSeen(sortedMessages);
            }

        } catch (error) {

            console.error('Failed to initialize chat:', error);

            this.errorMessage.set(
                this.getErrorMessage(error)
            );

        } finally {

            this.loading.set(false);

        }
    }

    private async markIncomingMessagesAsSeen(
        messages: ChatMessage[]
    ): Promise<void> {

        const sessionId = this.session()?.id;

        if (!sessionId || this.isClosed()) {
            return;
        }

        const ids = messages
            .filter(message =>
                message.chatSessionId === sessionId &&
                message.senderType === 'Admin' &&
                !message.seenAtUtc &&
                !this.pendingSeenMessageIds.has(message.id)
            )
            .map(message => message.id);

        if (ids.length === 0) {
            return;
        }

        ids.forEach(id => this.pendingSeenMessageIds.add(id));

        try {

            const result = await this.realtime.markMessagesSeen(
                sessionId,
                ids
            );

            this.applyMessagesSeen(result);

        } catch (error) {

            console.error('Failed to mark messages as seen:', error);

        } finally {

            ids.forEach(id => this.pendingSeenMessageIds.delete(id));

        }
    }

    private applyMessagesSeen(event: MessagesSeenEvent): void {

        if (
            this.session()?.id !== event.chatSessionId ||
            !event.messageIds?.length
        ) {
            return;
        }

        const seenAtUtc =
            event.seenAtUtc ?? new Date().toISOString();

        const seenIds = new Set(event.messageIds);

        this.messages.update(current =>
            current.map(message =>
                seenIds.has(message.id)
                    ? {
                        ...message,
                        seenAtUtc,
                        deliveryStatus: 'Seen'
                    }
                    : message
            )
        );
    }

    onMessageInput(event: Event): void {

        if (this.isClosed()) {
            return;
        }

        const input = event.target as HTMLTextAreaElement;

        this.messageText.set(
            input.value.slice(0, this.maxMessageLength())
        );
    }

    onMessageKeydown(event: KeyboardEvent): void {

        if (event.key !== 'Enter' || event.shiftKey) {
            return;
        }

        event.preventDefault();

        void this.sendMessage();
    }

    async sendMessage(): Promise<void> {

        const session = this.session();
        const content = this.messageText().trim();

        if (!session || !content || this.sending()) {
            return;
        }

        if (
            session.status === 'Closed' ||
            session.status === 'Expired'
        ) {
            this.messageText.set('');
            this.errorMessage.set(
                'This conversation is no longer active.'
            );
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

    private appendMessage(message: ChatMessage): void {

        this.messages.update(current => {

            const existing = current.find(
                item => item.id === message.id
            );

            if (!existing) {
                return [...current, message].sort(
                    (a, b) =>
                        new Date(a.sentAtUtc).getTime() -
                        new Date(b.sentAtUtc).getTime()
                );
            }

            return current.map(item =>
                item.id === message.id
                    ? {
                        ...message,
                        seenAtUtc: message.seenAtUtc ?? existing.seenAtUtc,
                        deliveryStatus:
                            message.seenAtUtc || existing.seenAtUtc
                                ? 'Seen'
                                : message.deliveryStatus
                    }
                    : item
            );
        });
    }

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
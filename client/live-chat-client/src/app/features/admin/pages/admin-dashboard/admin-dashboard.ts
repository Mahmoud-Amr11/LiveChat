import {
    Component,
    DestroyRef,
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

import { ChatSessionApiService } from '../../data-access/chat-session-api.service';

import {
    ChatSession,
    ChatMessage,
    OnlineUserPresence,
    MessagesSeenEvent
} from '../../models/chat-session.models';

@Component({
    selector: 'app-admin-dashboard',
    standalone: true,
    imports: [CommonModule],
    templateUrl: './admin-dashboard.html',
    styleUrl: './admin-dashboard.scss'
})
export class AdminDashboard implements OnInit {

    private readonly api = inject(ChatSessionApiService);
    private readonly tokenStorage = inject(TokenStorageService);
    private readonly realtime = inject(ChatRealtimeService);
    private readonly router = inject(Router);
    private readonly destroyRef = inject(DestroyRef);

    readonly admin = this.tokenStorage.getAuth();
    readonly adminId = this.admin?.userId ?? '';

    readonly sessions = signal<ChatSession[]>([]);
    readonly onlineUsers = signal<OnlineUserPresence[]>([]);

    readonly selectedSession = signal<ChatSession | null>(null);
    readonly messages = signal<ChatMessage[]>([]);
    readonly messageText = signal('');

    readonly loading = signal(false);
    readonly openingChatId = signal<string | null>(null);
    readonly sending = signal(false);
    readonly closingSessionId = signal<string | null>(null);

    readonly errorMessage = signal<string | null>(null);
    readonly successMessage = signal<string | null>(null);

    private readonly pendingSeenMessageIds = new Set<string>();

    readonly waitingSessions = computed(() =>
        this.sessions().filter(
            session => session.status === 'WaitingForAdmin'
        )
    );

    readonly activeSessions = computed(() =>
        this.sessions().filter(
            session => session.status === 'Active'
        )
    );

    readonly mySessions = computed(() =>
        this.activeSessions().filter(
            session => session.assignedAdminId === this.adminId
        )
    );

    readonly otherAdminSessions = computed(() =>
        this.activeSessions().filter(
            session => session.assignedAdminId !== this.adminId
        )
    );

    ngOnInit(): void {

        void this.realtime.connect().catch(error => {
            console.error('SignalR connection failed:', error);

            this.errorMessage.set(
                'Live updates are unavailable. Please refresh the page.'
            );
        });

        this.loadSessions();

        this.realtime.onlineUsers$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(users => {
                this.onlineUsers.set(users);
            });

        this.realtime.sessionCreated$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(session => {

                this.sessions.update(current => {
                    const exists = current.some(
                        item => item.id === session.id
                    );

                    if (exists) {
                        return current.map(item =>
                            item.id === session.id ? session : item
                        );
                    }

                    return [...current, session];
                });
            });

        this.realtime.sessionUpdated$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(session => {

                this.sessions.update(current => {
                    const exists = current.some(
                        item => item.id === session.id
                    );

                    if (!exists) {
                        return session.status === 'WaitingForAdmin' ||
                            session.status === 'Active'
                            ? [...current, session]
                            : current;
                    }

                    return current.map(item =>
                        item.id === session.id ? session : item
                    );
                });

                if (this.selectedSession()?.id === session.id) {
                    this.selectedSession.set(session);
                }
            });

        this.realtime.messages$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(message => {

                if (
                    this.selectedSession()?.id !== message.chatSessionId
                ) {
                    return;
                }

                this.appendMessage(message);

                if (message.senderType === 'User') {
                    void this.markIncomingMessagesAsSeen([message]);
                }
            });

        this.realtime.messagesSeen$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(event => {

                if (
                    this.selectedSession()?.id !== event.chatSessionId
                ) {
                    return;
                }

                this.applyMessagesSeen(event);
            });
    }

    loadSessions(): void {

        if (this.loading()) {
            return;
        }

        this.loading.set(true);
        this.errorMessage.set(null);

        this.api.getOpenSessions().subscribe({

            next: sessions => {
                this.sessions.set(sessions);
                this.loading.set(false);
            },

            error: (error: HttpErrorResponse) => {
                this.errorMessage.set(
                    this.getErrorMessage(error)
                );

                this.loading.set(false);
            }
        });
    }

    async openChat(session: ChatSession): Promise<void> {

        if (this.openingChatId()) {
            return;
        }

        if (
            session.status === 'Active' &&
            session.assignedAdminId !== this.adminId
        ) {
            this.errorMessage.set(
                'This conversation is assigned to another Admin.'
            );

            return;
        }

        this.openingChatId.set(session.id);
        this.errorMessage.set(null);
        this.successMessage.set(null);

        this.selectedSession.set(session);
        this.messages.set([]);
        this.pendingSeenMessageIds.clear();

        try {

            let currentSession = session;

            if (session.status === 'WaitingForAdmin') {

                currentSession = await firstValueFrom(
                    this.api.assignToMe(session.id)
                );

                this.sessions.update(items =>
                    items.map(item =>
                        item.id === currentSession.id
                            ? currentSession
                            : item
                    )
                );

                this.successMessage.set(
                    `You are now assigned to ${currentSession.userDisplayName}.`
                );
            }

            this.selectedSession.set(currentSession);

            await this.realtime.joinSession(currentSession.id);

            const history = await firstValueFrom(
                this.api.getMessages(currentSession.id)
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

            await this.markIncomingMessagesAsSeen(sortedMessages);

        } catch (error) {

            console.error('Unable to open chat:', error);

            this.errorMessage.set(
                this.getErrorMessage(error)
            );

        } finally {

            this.openingChatId.set(null);
        }
    }

    async closeChat(session: ChatSession): Promise<void> {

        if (!this.canCloseSession(session) || this.closingSessionId()) {
            return;
        }

        this.closingSessionId.set(session.id);
        this.errorMessage.set(null);
        this.successMessage.set(null);

        try {

            const closedSession = await firstValueFrom(
                this.api.closeSession(session.id)
            );

            this.sessions.update(current => {
                const exists = current.some(
                    item => item.id === closedSession.id
                );

                if (!exists) {
                    return [...current, closedSession];
                }

                return current.map(item =>
                    item.id === closedSession.id
                        ? closedSession
                        : item
                );
            });

            if (this.selectedSession()?.id === closedSession.id) {
                this.selectedSession.set(closedSession);
                this.messageText.set('');
            }

            this.successMessage.set(
                closedSession.status === 'Expired'
                    ? `The conversation with ${closedSession.userDisplayName} has expired.`
                    : `The conversation with ${closedSession.userDisplayName} has been closed.`
            );

        } catch (error) {

            console.error('Failed to close conversation:', error);

            this.errorMessage.set(
                this.getErrorMessage(error)
            );

        } finally {

            this.closingSessionId.set(null);
        }
    }

    canCloseSession(session: ChatSession): boolean {
        return session.status === 'Active' &&
            session.assignedAdminId === this.adminId;
    }

    private async markIncomingMessagesAsSeen(
        messages: ChatMessage[]
    ): Promise<void> {

        const sessionId = this.selectedSession()?.id;

        if (!sessionId) {
            return;
        }

        const ids = messages
            .filter(message =>
                message.chatSessionId === sessionId &&
                message.senderType === 'User' &&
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
            this.selectedSession()?.id !== event.chatSessionId ||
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

    getSessionForUser(userId: string): ChatSession | undefined {
        return this.sessions().find(
            session =>
                session.userId.toLowerCase() === userId.toLowerCase() &&
                (
                    session.status === 'WaitingForAdmin' ||
                    session.status === 'Active'
                )
        );
    }

    canOpenUserSession(session: ChatSession): boolean {
        return session.status === 'WaitingForAdmin' ||
            session.assignedAdminId === this.adminId;
    }

    openOnlineUserChat(user: OnlineUserPresence): void {

        const session = this.getSessionForUser(user.userId);

        if (!session) {
            this.errorMessage.set(
                `${user.displayName} is online but has not opened a chat session yet.`
            );

            return;
        }

        if (!this.canOpenUserSession(session)) {
            this.errorMessage.set(
                'This user is currently chatting with another Admin.'
            );

            return;
        }

        void this.openChat(session);
    }

    async sendMessage(): Promise<void> {

        const session = this.selectedSession();
        const content = this.messageText().trim();

        if (
            !session ||
            session.status !== 'Active' ||
            !content ||
            this.sending()
        ) {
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

    onMessageInput(event: Event): void {
        const input = event.target as HTMLTextAreaElement;
        this.messageText.set(input.value);
    }

    onMessageKeydown(event: KeyboardEvent): void {

        if (event.key !== 'Enter' || event.shiftKey) {
            return;
        }

        event.preventDefault();
        void this.sendMessage();
    }

    isAssignedToMe(session: ChatSession): boolean {
        return session.assignedAdminId === this.adminId;
    }

    isAssignedToOtherAdmin(session: ChatSession): boolean {
        return session.status === 'Active' &&
            !!session.assignedAdminId &&
            session.assignedAdminId !== this.adminId;
    }

    isSelected(session: ChatSession): boolean {
        return this.selectedSession()?.id === session.id;
    }

    isMyMessage(message: ChatMessage): boolean {
        return message.senderType === 'Admin' &&
            message.senderUserId === this.adminId;
    }

    formatDate(value: string): string {
        return new Date(value).toLocaleString();
    }

    logout(): void {

        void this.realtime.stop();

        this.tokenStorage.clear();

        this.router.navigateByUrl(
            '/auth/login',
            { replaceUrl: true }
        );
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
                return 'This chat is no longer available. Refresh the list.';
            }

            return 'Something went wrong while processing the request.';
        }

        return error instanceof Error
            ? error.message
            : 'An unexpected error occurred.';
    }
}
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

import { ChatSessionApiService } from '../../data-access/chat-session-api.service';

import {
    ChatSession,
    ChatMessage,
    OnlineUserPresence,
    MessagesSeenEvent
} from '../../models/chat-session.models';
import { ChatApiService } from '../../../chat/data-access/chat-api.service';
import { ChatAttachmentApiService } from '../../../chat/data-access/chat-attachment-api.service';

import {
    AttachmentUploadType,
    ChatAttachment,
    ChatSettings
} from '../../../chat/models/chat.models';
@Component({
    selector: 'app-admin-dashboard',
    standalone: true,
    imports: [CommonModule],
    templateUrl: './admin-dashboard.html',
    styleUrl: './admin-dashboard.scss'
})
export class AdminDashboard implements OnInit, OnDestroy {
    readonly AttachmentUploadType = AttachmentUploadType;
private readonly chatApi = inject(ChatApiService);
    private readonly attachmentApi = inject(ChatAttachmentApiService);
    private readonly api = inject(ChatSessionApiService);
    private readonly tokenStorage = inject(TokenStorageService);
    private readonly realtime = inject(ChatRealtimeService);
    private readonly router = inject(Router);
    private readonly destroyRef = inject(DestroyRef);

    readonly admin = this.tokenStorage.getAuth();
    readonly adminId = this.admin?.userId ?? '';

    readonly sessions = signal<ChatSession[]>([]);
    readonly onlineUsers = signal<OnlineUserPresence[]>([]);

    readonly openChats = signal<ChatSession[]>([]);
    readonly selectedSession = signal<ChatSession | null>(null);

    readonly messages = signal<ChatMessage[]>([]);
    readonly visibleMessages = computed(() =>
        this.messages().filter(message => message.senderType !== 'System' && message.messageType !== 'System')
    );
    readonly messagesBySession = signal<Record<string, ChatMessage[]>>({});
    readonly unreadCounts = signal<Record<string, number>>({});
    readonly draftsBySession = signal<Record<string, string>>({});

    readonly messageText = signal('');

    readonly loading = signal(false);
    readonly openingChatId = signal<string | null>(null);
    readonly sending = signal(false);
    readonly closingSessionId = signal<string | null>(null);

    readonly errorMessage = signal<string | null>(null);
    readonly successMessage = signal<string | null>(null);

    private readonly pendingSeenMessageIds = new Set<string>();
readonly chatSettings = signal<ChatSettings | null>(null);

readonly settingsMessageLength = signal<number | null>(null);
readonly settingsDurationMinutes = signal<number | null>(null);

readonly settingsLoading = signal(false);
readonly settingsSaving = signal(false);

readonly settingsError = signal<string | null>(null);
readonly settingsSuccess = signal<string | null>(null);
    readonly uploading = signal(false);
    readonly attachmentUrls = signal<Record<string, string>>({});
    readonly attachmentErrors = signal<Record<string, string>>({});
    private readonly attachmentRequests = new Set<string>();
    readonly recordingSessionId = signal<string | null>(null);
    readonly recordingSeconds = signal(0);
    private mediaRecorder: MediaRecorder | null = null;
    private mediaStream: MediaStream | null = null;
    private voiceChunks: Blob[] = [];
    private recordingStartedAt = 0;
    private recordingTimer: ReturnType<typeof setInterval> | null = null;
    private cancelCurrentRecording = false;
    private destroyed = false;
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
        this.loadSettings();

        this.realtime.onlineUsers$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(users => {
                this.onlineUsers.set(users);
            });

        this.realtime.sessionCreated$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(session => {
                this.updateSessionState(session);
            });

        this.realtime.sessionUpdated$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(session => {

                this.updateSessionState(session);

                if (
                    session.status === 'Closed' ||
                    session.status === 'Expired'
                ) {
                    if (this.recordingSessionId() === session.id) {
                        this.cancelVoiceRecording();
                    }
                    this.messageText.set('');

                    this.draftsBySession.update(current => ({
                        ...current,
                        [session.id]: ''
                    }));

                    void this.realtime.leaveSession(session.id)
                        .catch(error => {
                            console.error(
                                'Failed to leave closed chat:',
                                error
                            );
                        });
                }
            });

        this.realtime.messages$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(message => {

                const isOpen = this.openChats().some(
                    chat => chat.id === message.chatSessionId
                );

                if (!isOpen) {
                    return;
                }

                this.appendMessage(message);

                if (message.senderType === 'User') {

                    if (
                        this.selectedSession()?.id === message.chatSessionId
                    ) {
                        void this.markIncomingMessagesAsSeen(
                            message.chatSessionId,
                            [message]
                        );
                    } else {
                        this.unreadCounts.update(current => ({
                            ...current,
                            [message.chatSessionId]:
                                (current[message.chatSessionId] ?? 0) + 1
                        }));
                    }
                }
            });

        this.realtime.messagesSeen$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(event => {
                this.applyMessagesSeen(event);
            });
    }

    ngOnDestroy(): void {
        this.destroyed = true;
        this.cancelVoiceRecording();
        for (const url of Object.values(this.attachmentUrls())) {
            URL.revokeObjectURL(url);
        }
        void this.realtime.stop();
    }

    private loadSettings(): void {
        this.settingsLoading.set(true);
        this.chatApi.getSettings().subscribe({
            next: settings => {
                this.chatSettings.set(settings);
                this.settingsMessageLength.set(settings.maxUserMessageLength);
                this.settingsDurationMinutes.set(settings.maxUserChatDurationMinutes);
                this.settingsLoading.set(false);
            },
            error: error => {
                this.settingsError.set(this.getErrorMessage(error));
                this.settingsLoading.set(false);
            }
        });
    }

    async saveSettings(): Promise<void> {
        const maxUserMessageLength = this.settingsMessageLength();
        const maxUserChatDurationMinutes = this.settingsDurationMinutes();
        if (maxUserMessageLength === null || maxUserChatDurationMinutes === null ||
            maxUserMessageLength < 1 || maxUserMessageLength > 4000 || maxUserChatDurationMinutes < 1) {
            this.settingsError.set('Enter a message limit from 1 to 4000 and a chat duration of at least 1 minute.');
            return;
        }
        this.settingsSaving.set(true);
        this.settingsError.set(null);
        this.settingsSuccess.set(null);
        try {
            const settings = await firstValueFrom(this.chatApi.updateSettings({ maxUserMessageLength, maxUserChatDurationMinutes }));
            this.chatSettings.set(settings);
            this.settingsMessageLength.set(settings.maxUserMessageLength);
            this.settingsDurationMinutes.set(settings.maxUserChatDurationMinutes);
            this.settingsSuccess.set('Chat settings saved.');
        } catch (error) {
            this.settingsError.set(this.getErrorMessage(error));
        } finally {
            this.settingsSaving.set(false);
        }
    }

    onSettingInput(event: Event, field: 'length' | 'duration'): void {
        const value = Number((event.target as HTMLInputElement).value);
        if (field === 'length') this.settingsMessageLength.set(Number.isFinite(value) ? value : null);
        else this.settingsDurationMinutes.set(Number.isFinite(value) ? value : null);
    }

    async onAttachmentSelected(event: Event, type: AttachmentUploadType): Promise<void> {
        const input = event.target as HTMLInputElement;
        const file = input.files?.[0];
        input.value = '';
        const session = this.selectedSession();
        if (!file || !session) return;
        if (file.size <= 0 || file.size > 10 * 1024 * 1024) {
            this.errorMessage.set('Files must be between 1 byte and 10 MB.');
            return;
        }
        const ext = file.name.split('.').pop()?.toLowerCase() ?? '';
        const allowed = type === AttachmentUploadType.Image
            ? ['jpg', 'jpeg', 'png', 'gif', 'webp']
            : ['pdf', 'txt', 'doc', 'docx', 'xls', 'xlsx', 'csv'];
        if (!allowed.includes(ext)) {
            this.errorMessage.set('This file type is not supported.');
            return;
        }
        await this.uploadAttachment(file, type);
    }

    private async uploadAttachment(file: File, type: AttachmentUploadType, durationSeconds?: number): Promise<void> {
        const session = this.selectedSession();
        if (!session || session.status !== 'Active' || session.assignedAdminId !== this.adminId || this.uploading()) return;
        this.uploading.set(true);
        this.errorMessage.set(null);
        try {
            const message = await firstValueFrom(this.attachmentApi.upload(session.id, file, type, durationSeconds));
            this.appendMessage(message);
        } catch (error) {
            this.errorMessage.set(this.getErrorMessage(error));
        } finally {
            this.uploading.set(false);
        }
    }

    async startVoiceRecording(): Promise<void> {
        const session = this.selectedSession();
        if (!session || session.status !== 'Active' || session.assignedAdminId !== this.adminId || this.recordingSessionId()) return;
        if (!navigator.mediaDevices?.getUserMedia || typeof MediaRecorder === 'undefined') {
            this.errorMessage.set('Voice recording is not supported by this browser.');
            return;
        }
        this.errorMessage.set(null);
        try {
            const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
            if (this.destroyed) {
                stream.getTracks().forEach(track => track.stop());
                return;
            }
            const candidates = ['audio/webm;codecs=opus', 'audio/webm', 'audio/ogg;codecs=opus', 'audio/ogg', 'audio/mp4'];
            const mime = candidates.find(type => MediaRecorder.isTypeSupported(type));
            const recorder = mime ? new MediaRecorder(stream, { mimeType: mime }) : new MediaRecorder(stream);
            const contentType = (recorder.mimeType || mime || 'audio/webm').split(';')[0].toLowerCase();
            const extension = this.getVoiceExtension(contentType);
            if (!extension) {
                stream.getTracks().forEach(track => track.stop());
                throw new Error('This browser produced an unsupported audio format.');
            }
            this.mediaRecorder = recorder;
            this.mediaStream = stream;
            this.voiceChunks = [];
            this.cancelCurrentRecording = false;
            this.recordingStartedAt = Date.now();
            this.recordingSeconds.set(0);
            this.recordingSessionId.set(session.id);
            recorder.ondataavailable = event => {
                if (event.data.size > 0) this.voiceChunks.push(event.data);
            };
            recorder.onerror = () => {
                this.errorMessage.set('An error occurred while recording audio.');
                this.cancelVoiceRecording();
            };
            recorder.onstop = () => {
                const cancelled = this.cancelCurrentRecording;
                const duration = Math.max(1, Math.round((Date.now() - this.recordingStartedAt) / 1000));
                const blob = new Blob(this.voiceChunks, { type: contentType });
                this.stopMediaStream();
                this.clearRecordingTimer();
                this.mediaRecorder = null;
                this.recordingSessionId.set(null);
                this.recordingSeconds.set(0);
                this.voiceChunks = [];
                if (cancelled || !blob.size) return;
                if (blob.size > 10 * 1024 * 1024) {
                    this.errorMessage.set('The voice recording exceeded the 10 MB limit.');
                    return;
                }
                const file = new File([blob], `voice-message-${Date.now()}.${extension}`, { type: contentType });
                void this.uploadAttachmentForSession(session.id, file, duration);
            };
            recorder.start();
            this.recordingTimer = setInterval(() => {
                this.recordingSeconds.set(Math.floor((Date.now() - this.recordingStartedAt) / 1000));
            }, 500);
        } catch (error) {
            this.recordingSessionId.set(null);
            this.stopMediaStream();
            this.errorMessage.set(this.getErrorMessage(error));
        }
    }

    private async uploadAttachmentForSession(sessionId: string, file: File, durationSeconds: number): Promise<void> {
        if (this.uploading()) return;
        this.uploading.set(true);
        this.errorMessage.set(null);
        try {
            const message = await firstValueFrom(this.attachmentApi.upload(sessionId, file, AttachmentUploadType.Voice, durationSeconds));
            this.appendMessage(message);
        } catch (error) {
            this.errorMessage.set(this.getErrorMessage(error));
        } finally {
            this.uploading.set(false);
        }
    }

    stopVoiceRecording(): void {
        if (this.mediaRecorder && this.mediaRecorder.state !== 'inactive') this.mediaRecorder.stop();
    }

    cancelVoiceRecording(): void {
        this.cancelCurrentRecording = true;
        if (this.mediaRecorder && this.mediaRecorder.state !== 'inactive') {
            this.mediaRecorder.stop();
            return;
        }
        this.stopMediaStream();
        this.clearRecordingTimer();
        this.mediaRecorder = null;
        this.recordingSessionId.set(null);
        this.recordingSeconds.set(0);
        this.voiceChunks = [];
    }

    isRecording(): boolean { return this.recordingSessionId() !== null; }
    formatRecordingTime(): string { return this.formatDuration(this.recordingSeconds()); }

    private getVoiceExtension(contentType: string): string | null {
        const extensions: Record<string, string> = { 'audio/webm': 'webm', 'audio/ogg': 'ogg', 'audio/mp4': 'm4a' };
        return extensions[contentType] ?? null;
    }

    private stopMediaStream(): void {
        this.mediaStream?.getTracks().forEach(track => track.stop());
        this.mediaStream = null;
    }

    private clearRecordingTimer(): void {
        if (this.recordingTimer) clearInterval(this.recordingTimer);
        this.recordingTimer = null;
    }

    private loadAttachmentUrls(messages: ChatMessage[]): void {
        for (const attachment of messages.flatMap(message => message.attachments ?? [])) {
            if (this.attachmentUrls()[attachment.id] || this.attachmentRequests.has(attachment.id)) continue;
            this.attachmentRequests.add(attachment.id);
            this.attachmentApi.download(attachment.id).subscribe({
                next: blob => this.attachmentUrls.update(urls => ({ ...urls, [attachment.id]: URL.createObjectURL(blob) })),
                error: () => {
                    this.attachmentRequests.delete(attachment.id);
                    this.attachmentErrors.update(errors => ({ ...errors, [attachment.id]: 'Could not load this attachment.' }));
                },
                complete: () => this.attachmentRequests.delete(attachment.id)
            });
        }
    }

    getAttachmentUrl(id: string): string | null { return this.attachmentUrls()[id] ?? null; }
    getAttachmentError(id: string): string | null { return this.attachmentErrors()[id] ?? null; }
    isImageAttachment(attachment: ChatAttachment): boolean { return attachment.attachmentType === 'Image'; }
    isVoiceAttachment(attachment: ChatAttachment): boolean { return attachment.attachmentType === 'Voice'; }
    formatFileSize(bytes: number): string { return bytes < 1024 * 1024 ? `${(bytes / 1024).toFixed(1)} KB` : `${(bytes / (1024 * 1024)).toFixed(1)} MB`; }
    formatDuration(seconds: number | null): string { const total = Math.max(0, seconds ?? 0); return `${Math.floor(total / 60).toString().padStart(2, '0')}:${(total % 60).toString().padStart(2, '0')}`; }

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

        const existingTab = this.openChats().find(
            chat => chat.id === session.id
        );

        if (existingTab) {
            this.selectChatTab(existingTab);
            return;
        }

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

        try {

            let currentSession = session;

            if (session.status === 'WaitingForAdmin') {

                currentSession = await firstValueFrom(
                    this.api.assignToMe(session.id)
                );

                this.updateSessionState(currentSession);

                this.successMessage.set(
                    `You are now assigned to ${currentSession.userDisplayName}.`
                );
            }

            this.openChats.update(current => [
                ...current.filter(item => item.id !== currentSession.id),
                currentSession
            ]);

            this.messagesBySession.update(current => ({
                ...current,
                [currentSession.id]:
                    current[currentSession.id] ?? []
            }));

            this.unreadCounts.update(current => ({
                ...current,
                [currentSession.id]: current[currentSession.id] ?? 0
            }));

            this.selectedSession.set(currentSession);
            this.messages.set(
                this.messagesBySession()[currentSession.id] ?? []
            );
            this.messageText.set(
                this.draftsBySession()[currentSession.id] ?? ''
            );

            await this.realtime.joinSession(currentSession.id);

            const history = await firstValueFrom(
                this.api.getMessages(currentSession.id)
            );

            const liveMessages =
                this.messagesBySession()[currentSession.id] ?? [];

            const byId = new Map<string, ChatMessage>();

            for (const message of history) {
                byId.set(message.id, message);
            }

            for (const liveMessage of liveMessages) {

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

            this.setSessionMessages(
                currentSession.id,
                sortedMessages
            );
            this.loadAttachmentUrls(sortedMessages);

            if (this.selectedSession()?.id === currentSession.id) {
                await this.markIncomingMessagesAsSeen(
                    currentSession.id,
                    sortedMessages
                );
            }

        } catch (error) {

            console.error('Unable to open chat:', error);

            this.errorMessage.set(
                this.getErrorMessage(error)
            );

        } finally {

            this.openingChatId.set(null);
        }
    }

    selectChatTab(session: ChatSession): void {

        const currentSession = this.openChats().find(
            chat => chat.id === session.id
        );

        if (!currentSession) {
            return;
        }

        this.selectedSession.set(currentSession);

        this.messages.set(
            this.messagesBySession()[currentSession.id] ?? []
        );

        this.messageText.set(
            this.draftsBySession()[currentSession.id] ?? ''
        );

        this.unreadCounts.update(current => ({
            ...current,
            [currentSession.id]: 0
        }));

        if (currentSession.status === 'Active') {
            void this.markIncomingMessagesAsSeen(
                currentSession.id,
                this.messages()
            );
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

            this.updateSessionState(closedSession);

            this.messageText.set('');

            this.draftsBySession.update(current => ({
                ...current,
                [closedSession.id]: ''
            }));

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

    private updateSessionState(session: ChatSession): void {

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

        this.openChats.update(current =>
            current.map(item =>
                item.id === session.id ? session : item
            )
        );

        if (this.selectedSession()?.id === session.id) {
            this.selectedSession.set(session);
        }
    }

    private setSessionMessages(
        sessionId: string,
        messages: ChatMessage[]
    ): void {

        this.messagesBySession.update(current => ({
            ...current,
            [sessionId]: messages
        }));

        if (this.selectedSession()?.id === sessionId) {
            this.messages.set(messages);
        }
    }

    private async markIncomingMessagesAsSeen(
        sessionId: string,
        messages: ChatMessage[]
    ): Promise<void> {

        const session = this.openChats().find(
            chat => chat.id === sessionId
        );

        if (
            !session ||
            session.status !== 'Active' ||
            this.selectedSession()?.id !== sessionId
        ) {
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

        if (!event.messageIds?.length) {
            return;
        }

        const seenAtUtc =
            event.seenAtUtc ?? new Date().toISOString();

        const seenIds = new Set(event.messageIds);

        const currentMessages =
            this.messagesBySession()[event.chatSessionId];

        if (!currentMessages) {
            return;
        }

        const updatedMessages = currentMessages.map(message =>
            seenIds.has(message.id)
                ? {
                    ...message,
                    seenAtUtc,
                    deliveryStatus: 'Seen'
                }
                : message
        );

        this.setSessionMessages(
            event.chatSessionId,
            updatedMessages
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

        if (content.length > 4000) {
            this.errorMessage.set('Message cannot exceed 4000 characters.');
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

            this.draftsBySession.update(current => ({
                ...current,
                [session.id]: ''
            }));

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
        const value = input.value;
        const sessionId = this.selectedSession()?.id;

        this.messageText.set(value);

        if (sessionId) {
            this.draftsBySession.update(current => ({
                ...current,
                [sessionId]: value
            }));
        }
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

        const currentMessages =
            this.messagesBySession()[message.chatSessionId] ?? [];

        const existing = currentMessages.find(
            item => item.id === message.id
        );

        let updatedMessages: ChatMessage[];

        if (!existing) {

            updatedMessages = [...currentMessages, message].sort(
                (a, b) =>
                    new Date(a.sentAtUtc).getTime() -
                    new Date(b.sentAtUtc).getTime()
            );

        } else {

            updatedMessages = currentMessages.map(item =>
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
        }

        this.setSessionMessages(
            message.chatSessionId,
            updatedMessages
        );
        this.loadAttachmentUrls([message]);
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

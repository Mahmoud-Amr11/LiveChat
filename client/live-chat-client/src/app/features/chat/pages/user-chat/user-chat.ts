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
import { ChatAttachmentApiService } from '../../data-access/chat-attachment-api.service';

import {
    AttachmentUploadType,
    ChatAttachment,
    ChatMessage,
    ChatSession,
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
    private readonly attachmentApi = inject(ChatAttachmentApiService);
    private readonly realtime = inject(ChatRealtimeService);
    private readonly tokenStorage = inject(TokenStorageService);
    private readonly router = inject(Router);
    private readonly destroyRef = inject(DestroyRef);

    readonly auth = this.tokenStorage.getAuth();
    readonly userId = this.auth?.userId ?? '';
    readonly AttachmentUploadType = AttachmentUploadType;

    readonly session = signal<ChatSession | null>(null);
    readonly messages = signal<ChatMessage[]>([]);
    readonly settings = signal<ChatSettings | null>(null);
    readonly messageText = signal('');

    readonly loading = signal(true);
    readonly openingChat = signal(false);
    readonly sending = signal(false);
    readonly uploading = signal(false);
    readonly errorMessage = signal<string | null>(null);

    readonly attachmentUrls = signal<Record<string, string>>({});
    readonly attachmentLoadingIds = signal<string[]>([]);
    readonly attachmentErrors = signal<Record<string, string>>({});

    readonly recordingSessionId = signal<string | null>(null);
    readonly recordingSeconds = signal(0);

    private readonly pendingSeenMessageIds = new Set<string>();
    private readonly attachmentRequests = new Set<string>();
    private mediaRecorder: MediaRecorder | null = null;
    private mediaStream: MediaStream | null = null;
    private voiceChunks: Blob[] = [];
    private recordingStartedAt = 0;
    private recordingTimer: ReturnType<typeof setInterval> | null = null;
    private cancelCurrentRecording = false;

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

    readonly canSend = computed(() => {
        const status = this.session()?.status;
        return status === 'WaitingForAdmin' || status === 'Active';
    });

    ngOnInit(): void {
        void this.realtime.connect().catch(error => {
            console.error('SignalR connection failed:', error);
            this.errorMessage.set('Live updates are unavailable. Please refresh the page.');
        });

        this.realtime.messages$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(message => {
                if (this.session()?.id !== message.chatSessionId) {
                    return;
                }

                this.appendMessage(message);

                if (message.senderType === 'Admin' && !this.isClosed()) {
                    void this.markIncomingMessagesAsSeen([message]);
                }
            });

        this.realtime.messagesSeen$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(event => this.applyMessagesSeen(event));

        this.realtime.sessionUpdated$
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe(updatedSession => {
                if (this.session()?.id !== updatedSession.id) {
                    return;
                }

                this.session.set(updatedSession);

                if (updatedSession.status === 'Closed' || updatedSession.status === 'Expired') {
                    this.messageText.set('');
                    this.cancelVoiceRecording();
                    void this.realtime.leaveSession(updatedSession.id).catch(error => {
                        console.error('Failed to leave closed chat session:', error);
                    });
                }
            });

        this.loadSettings();
        this.loadCurrentSession();
    }

    ngOnDestroy(): void {
        this.cancelCurrentRecording = true;

        if (this.mediaRecorder && this.mediaRecorder.state !== 'inactive') {
            this.mediaRecorder.stop();
        }

        this.stopMediaStream();
        this.clearRecordingTimer();

        const sessionId = this.session()?.id;
        if (sessionId) {
            void this.realtime.leaveSession(sessionId);
        }

        for (const url of Object.values(this.attachmentUrls())) {
            URL.revokeObjectURL(url);
        }
    }

    private loadSettings(): void {
        this.api.getSettings().subscribe({
            next: settings => {
                if (settings.maxUserMessageLength > 0) {
                    this.settings.set(settings);
                }
            },
            error: error => {
                console.error('Failed to load chat settings:', error);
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
                this.errorMessage.set(this.getErrorMessage(error));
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
            const session = await firstValueFrom(this.api.openSession());
            await this.activateSession(session);
        } catch (error) {
            console.error('Failed to start chat:', error);
            this.errorMessage.set(this.getErrorMessage(error));
        } finally {
            this.openingChat.set(false);
        }
    }

    private async activateSession(session: ChatSession): Promise<void> {
        this.session.set(session);
        this.messages.set([]);
        this.pendingSeenMessageIds.clear();

        try {
            const sessionIsClosed = session.status === 'Closed' || session.status === 'Expired';

            if (!sessionIsClosed) {
                await this.realtime.joinSession(session.id);
            }

            const history = await firstValueFrom(this.api.getMessages(session.id));
            const liveMessages = this.messages();
            const mergedMessages = this.mergeMessages(history, liveMessages);

            this.messages.set(mergedMessages);
            this.loadAttachmentUrls(mergedMessages);

            if (!this.isClosed()) {
                await this.markIncomingMessagesAsSeen(mergedMessages);
            }
        } catch (error) {
            console.error('Failed to initialize chat:', error);
            this.errorMessage.set(this.getErrorMessage(error));
        } finally {
            this.loading.set(false);
        }
    }

    private async markIncomingMessagesAsSeen(messages: ChatMessage[]): Promise<void> {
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
            const result = await this.realtime.markMessagesSeen(sessionId, ids);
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

        const seenAtUtc = event.seenAtUtc ?? new Date().toISOString();
        const seenIds = new Set(event.messageIds);

        this.messages.update(current => current.map(message => seenIds.has(message.id)
            ? { ...message, seenAtUtc, deliveryStatus: 'Seen' }
            : message
        ));
    }

    onMessageInput(event: Event): void {
        if (this.isClosed()) {
            return;
        }

        const input = event.target as HTMLTextAreaElement;
        this.messageText.set(input.value.slice(0, this.maxMessageLength()));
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

        if (!session || !content || this.sending() || !this.canSend()) {
            return;
        }

        if (content.length > this.maxMessageLength()) {
            this.errorMessage.set(`Message cannot exceed ${this.maxMessageLength()} characters.`);
            return;
        }

        this.sending.set(true);
        this.errorMessage.set(null);

        try {
            await this.realtime.sendTextMessage(session.id, content);
            this.messageText.set('');
        } catch (error) {
            console.error('Failed to send message:', error);
            this.errorMessage.set(this.getErrorMessage(error));
        } finally {
            this.sending.set(false);
        }
    }

    isMyMessage(message: ChatMessage): boolean {
        return message.senderType === 'User' && message.senderUserId === this.userId;
    }

    isSystemMessage(message: ChatMessage): boolean {
        return message.senderType === 'System' || message.messageType === 'System';
    }

    isImageAttachment(attachment: ChatAttachment): boolean {
        return attachment.attachmentType === 'Image';
    }

    isVoiceAttachment(attachment: ChatAttachment): boolean {
        return attachment.attachmentType === 'Voice';
    }

    getAttachmentUrl(attachmentId: string): string | null {
        return this.attachmentUrls()[attachmentId] ?? null;
    }

    isAttachmentLoading(attachmentId: string): boolean {
        return this.attachmentLoadingIds().includes(attachmentId);
    }

    getAttachmentError(attachmentId: string): string | null {
        return this.attachmentErrors()[attachmentId] ?? null;
    }

    formatTime(value: string): string {
        const date = new Date(value);
        if (Number.isNaN(date.getTime())) {
            return '';
        }
        return date.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    }

    formatExpiry(value: string): string {
        const date = new Date(value);
        return Number.isNaN(date.getTime()) ? '' : date.toLocaleString();
    }

    formatFileSize(sizeInBytes: number): string {
        if (sizeInBytes < 1024) {
            return `${sizeInBytes} B`;
        }
        if (sizeInBytes < 1024 * 1024) {
            return `${(sizeInBytes / 1024).toFixed(1)} KB`;
        }
        return `${(sizeInBytes / (1024 * 1024)).toFixed(1)} MB`;
    }

    formatDuration(seconds: number | null): string {
        const total = Math.max(0, seconds ?? 0);
        const minutes = Math.floor(total / 60).toString().padStart(2, '0');
        const remainingSeconds = (total % 60).toString().padStart(2, '0');
        return `${minutes}:${remainingSeconds}`;
    }

    formatRecordingTime(): string {
        return this.formatDuration(this.recordingSeconds());
    }

    async onAttachmentSelected(
        event: Event,
        attachmentType: AttachmentUploadType
    ): Promise<void> {
        const input = event.target as HTMLInputElement;
        const file = input.files?.[0];
        input.value = '';

        if (file) {
            await this.uploadAttachment(file, attachmentType);
        }
    }

    async uploadAttachment(
        file: File,
        attachmentType: AttachmentUploadType,
        durationSeconds?: number
    ): Promise<void> {
        const session = this.session();

        if (!session || !this.canSend() || this.uploading()) {
            return;
        }

        if (file.size <= 0 || file.size > 10 * 1024 * 1024) {
            this.errorMessage.set('Files must be between 1 byte and 10 MB.');
            return;
        }

        const normalizedFile = this.normalizeAttachmentFile(file, attachmentType);
        if (!normalizedFile) {
            this.errorMessage.set('This file type is not supported.');
            return;
        }

        this.uploading.set(true);
        this.errorMessage.set(null);

        try {
            const message = await firstValueFrom(
                this.attachmentApi.upload(session.id, normalizedFile, attachmentType, durationSeconds)
            );
            this.appendMessage(message);
        } catch (error) {
            console.error('Attachment upload failed:', error);
            this.errorMessage.set(this.getErrorMessage(error));
        } finally {
            this.uploading.set(false);
        }
    }

    async startVoiceRecording(): Promise<void> {
        if (!this.canSend() || this.recordingSessionId() || !this.session()) {
            return;
        }

        if (!navigator.mediaDevices?.getUserMedia || typeof MediaRecorder === 'undefined') {
            this.errorMessage.set('Voice recording is not supported by this browser.');
            return;
        }

        this.errorMessage.set(null);

        try {
            const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
            const mimeCandidates = [
                'audio/webm;codecs=opus',
                'audio/webm',
                'audio/ogg;codecs=opus',
                'audio/ogg',
                'audio/mp4'
            ];
            const supportedMime = mimeCandidates.find(type => MediaRecorder.isTypeSupported(type));
            const recorder = supportedMime
                ? new MediaRecorder(stream, { mimeType: supportedMime })
                : new MediaRecorder(stream);
            const contentType = (recorder.mimeType || supportedMime || 'audio/webm')
                .split(';')[0]
                .toLowerCase();
            const extension = this.getVoiceExtension(contentType);

            if (!extension) {
                stream.getTracks().forEach(track => track.stop());
                throw new Error('This browser produced an unsupported audio format.');
            }

            const sessionId = this.session()!.id;
            this.mediaRecorder = recorder;
            this.mediaStream = stream;
            this.voiceChunks = [];
            this.cancelCurrentRecording = false;
            this.recordingStartedAt = Date.now();
            this.recordingSeconds.set(0);
            this.recordingSessionId.set(sessionId);

            recorder.ondataavailable = event => {
                if (event.data.size > 0) {
                    this.voiceChunks.push(event.data);
                }
            };

            recorder.onerror = () => {
                this.errorMessage.set('An error occurred while recording audio.');
                this.cancelVoiceRecording();
            };

            recorder.onstop = () => {
                const wasCancelled = this.cancelCurrentRecording;
                const duration = Math.max(1, Math.round((Date.now() - this.recordingStartedAt) / 1000));
                const blob = new Blob([...this.voiceChunks], { type: contentType });

                this.stopMediaStream();
                this.clearRecordingTimer();
                this.mediaRecorder = null;
                this.recordingSessionId.set(null);
                this.recordingSeconds.set(0);
                this.voiceChunks = [];

                if (wasCancelled || blob.size === 0) {
                    return;
                }

                if (blob.size > 10 * 1024 * 1024) {
                    this.errorMessage.set('The voice recording exceeded the 10 MB limit.');
                    return;
                }

                const file = new File(
                    [blob],
                    `voice-message-${Date.now()}.${extension}`,
                    { type: contentType }
                );
                void this.uploadAttachment(file, AttachmentUploadType.Voice, duration);
            };

            recorder.start();
            this.recordingTimer = setInterval(() => {
                this.recordingSeconds.set(Math.floor((Date.now() - this.recordingStartedAt) / 1000));
            }, 500);
        } catch (error) {
            console.error('Unable to start voice recording:', error);
            this.recordingSessionId.set(null);
            this.stopMediaStream();
            this.errorMessage.set(this.getErrorMessage(error));
        }
    }

    stopVoiceRecording(): void {
        if (!this.mediaRecorder || this.mediaRecorder.state === 'inactive') {
            return;
        }
        this.mediaRecorder.stop();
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

    isRecording(): boolean {
        return this.recordingSessionId() !== null;
    }

    logout(): void {
        void this.realtime.stop();
        this.tokenStorage.clear();
        this.router.navigateByUrl('/auth/login', { replaceUrl: true });
    }

    private appendMessage(message: ChatMessage): void {
        this.messages.update(current => {
            const existing = current.find(item => item.id === message.id);

            if (!existing) {
                return [...current, message].sort(
                    (a, b) => new Date(a.sentAtUtc).getTime() - new Date(b.sentAtUtc).getTime()
                );
            }

            return current.map(item => item.id === message.id
                ? {
                    ...existing,
                    ...message,
                    seenAtUtc: message.seenAtUtc ?? existing.seenAtUtc,
                    deliveryStatus: message.seenAtUtc || existing.seenAtUtc
                        ? 'Seen'
                        : message.deliveryStatus || existing.deliveryStatus
                }
                : item
            );
        });

        this.loadAttachmentUrls([message]);
    }

    private mergeMessages(history: ChatMessage[], liveMessages: ChatMessage[]): ChatMessage[] {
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

            const seenAtUtc = existing.seenAtUtc ?? liveMessage.seenAtUtc;
            byId.set(liveMessage.id, {
                ...existing,
                ...liveMessage,
                seenAtUtc,
                deliveryStatus: seenAtUtc
                    ? 'Seen'
                    : liveMessage.deliveryStatus || existing.deliveryStatus
            });
        }

        return Array.from(byId.values()).sort(
            (a, b) => new Date(a.sentAtUtc).getTime() - new Date(b.sentAtUtc).getTime()
        );
    }

    private normalizeAttachmentFile(
        file: File,
        attachmentType: AttachmentUploadType
    ): File | null {
        const extension = file.name.split('.').pop()?.toLowerCase() ?? '';
        const mimeTypes: Record<string, string> = {
            jpg: 'image/jpeg',
            jpeg: 'image/jpeg',
            png: 'image/png',
            gif: 'image/gif',
            webp: 'image/webp',
            pdf: 'application/pdf',
            txt: 'text/plain',
            doc: 'application/msword',
            docx: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
            xls: 'application/vnd.ms-excel',
            xlsx: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
            csv: 'text/csv',
            mp3: 'audio/mpeg',
            wav: 'audio/wav',
            ogg: 'audio/ogg',
            webm: 'audio/webm',
            m4a: 'audio/mp4',
            mp4: 'audio/mp4'
        };
        const contentType = mimeTypes[extension];

        if (!contentType) {
            return null;
        }

        const allowedExtensions: Record<AttachmentUploadType, string[]> = {
            [AttachmentUploadType.Image]: ['jpg', 'jpeg', 'png', 'gif', 'webp'],
            [AttachmentUploadType.Document]: ['pdf', 'txt', 'doc', 'docx', 'xls', 'xlsx', 'csv'],
            [AttachmentUploadType.Voice]: ['mp3', 'wav', 'ogg', 'webm', 'm4a', 'mp4']
        };

        if (!allowedExtensions[attachmentType].includes(extension)) {
            return null;
        }

        return new File([file], file.name, {
            type: contentType,
            lastModified: file.lastModified
        });
    }

    private loadAttachmentUrls(messages: ChatMessage[]): void {
        for (const message of messages) {
            for (const attachment of message.attachments ?? []) {
                void this.loadAttachmentUrl(attachment.id);
            }
        }
    }

    private async loadAttachmentUrl(attachmentId: string): Promise<void> {
        if (this.attachmentUrls()[attachmentId] || this.attachmentRequests.has(attachmentId)) {
            return;
        }

        this.attachmentRequests.add(attachmentId);
        this.attachmentLoadingIds.update(current => [...current, attachmentId]);
        this.attachmentErrors.update(current => {
            const next = { ...current };
            delete next[attachmentId];
            return next;
        });

        try {
            const blob = await firstValueFrom(this.attachmentApi.download(attachmentId));
            const objectUrl = URL.createObjectURL(blob);
            this.attachmentUrls.update(current => ({ ...current, [attachmentId]: objectUrl }));
        } catch (error) {
            console.error('Failed to load attachment:', error);
            this.attachmentErrors.update(current => ({
                ...current,
                [attachmentId]: 'Could not load this attachment.'
            }));
        } finally {
            this.attachmentRequests.delete(attachmentId);
            this.attachmentLoadingIds.update(current => current.filter(id => id !== attachmentId));
        }
    }

    private getVoiceExtension(contentType: string): string | null {
        const extensions: Record<string, string> = {
            'audio/webm': 'webm',
            'audio/ogg': 'ogg',
            'audio/mp4': 'm4a',
            'audio/mpeg': 'mp3',
            'audio/wav': 'wav',
            'audio/x-wav': 'wav',
            'audio/x-m4a': 'm4a'
        };
        return extensions[contentType] ?? null;
    }

    private stopMediaStream(): void {
        this.mediaStream?.getTracks().forEach(track => track.stop());
        this.mediaStream = null;
    }

    private clearRecordingTimer(): void {
        if (this.recordingTimer) {
            clearInterval(this.recordingTimer);
            this.recordingTimer = null;
        }
    }

    private getErrorMessage(error: unknown): string {
        if (error instanceof HttpErrorResponse) {
            const errors = error.error?.errors ?? error.error?.Errors;
            if (Array.isArray(errors)) {
                return errors.join(' ');
            }
            if (typeof error.error === 'string' && error.error.trim()) {
                return error.error;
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

        return error instanceof Error ? error.message : 'An unexpected error occurred.';
    }
}
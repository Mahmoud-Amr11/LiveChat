
import {
    Component,
    OnInit,
    computed,
    inject,
    signal
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';

import { TokenStorageService } from '../../../../core/services/token-storage.service';
import { ChatSessionApiService } from '../../data-access/chat-session-api.service';
import { ChatSession } from '../../models/chat-session.models';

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
    private readonly router = inject(Router);

    readonly sessions = signal<ChatSession[]>([]);
    readonly loading = signal(false);
    readonly assigningId = signal<string | null>(null);
    readonly errorMessage = signal<string | null>(null);
    readonly successMessage = signal<string | null>(null);

    readonly admin = this.tokenStorage.getAuth();
    readonly adminId = this.admin?.userId ?? '';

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

    ngOnInit(): void {
        this.loadSessions();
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

    assignSession(session: ChatSession): void {
        if (
            session.status !== 'WaitingForAdmin' ||
            this.assigningId()
        ) {
            return;
        }

        this.assigningId.set(session.id);
        this.errorMessage.set(null);
        this.successMessage.set(null);

        this.api.assignToMe(session.id).subscribe({
            next: updatedSession => {
                this.sessions.update(current =>
                    current.map(item =>
                        item.id === updatedSession.id
                            ? updatedSession
                            : item
                    )
                );

                this.assigningId.set(null);
                this.successMessage.set(
                    `Chat with ${updatedSession.userDisplayName} assigned successfully.`
                );
            },
            error: (error: HttpErrorResponse) => {
                this.assigningId.set(null);
                this.errorMessage.set(
                    this.getErrorMessage(error)
                );

                // Refresh because another Admin may have claimed it.
                this.loadSessions();
            }
        });
    }

    logout(): void {
        this.tokenStorage.clear();

        this.router.navigateByUrl(
            '/auth/login',
            { replaceUrl: true }
        );
    }

    formatDate(value: string): string {
        return new Date(value).toLocaleString();
    }

    isAssignedToMe(session: ChatSession): boolean {
        return session.assignedAdminId === this.adminId;
    }

    isAssignedToOtherAdmin(session: ChatSession): boolean {
        return session.status === 'Active' &&
            !!session.assignedAdminId &&
            session.assignedAdminId !== this.adminId;
    }

    private getErrorMessage(error: HttpErrorResponse): string {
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
            return 'You are not authorized to view these chats.';
        }

        return 'Something went wrong while loading chat sessions.';
    }
}

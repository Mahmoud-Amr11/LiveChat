
import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';

import { API_BASE_URL } from '../../../core/config/api.config';

import {
    ChatSession,
    ChatMessage,
    ChatSettings
} from '../models/chat.models';

@Injectable({
    providedIn: 'root'
})
export class ChatApiService {
    private readonly http = inject(HttpClient);

    private readonly sessionsUrl = `${API_BASE_URL}/chat-sessions`;
    private readonly settingsUrl = `${API_BASE_URL}/chat-settings`;

    // Get the current user's open session.
    getMySession(): Observable<ChatSession | null> {
        return this.http.get<ChatSession | null>(
            `${this.sessionsUrl}/me`
        );
    }

    // Open a new session or return the existing one.
    openSession(): Observable<ChatSession> {
        return this.http.post<ChatSession>(
            this.sessionsUrl,
            {}
        );
    }

    // Get previous messages.
    getMessages(sessionId: string): Observable<ChatMessage[]> {
        const params = new HttpParams()
            .set('page', '1')
            .set('pageSize', '100');

        return this.http.get<ChatMessage[]>(
            `${this.sessionsUrl}/${sessionId}/messages`,
            { params }
        );
    }

    // Get message length and chat duration settings.
    getSettings(): Observable<ChatSettings> {
        return this.http.get<ChatSettings>(
            this.settingsUrl
        );
    }
}

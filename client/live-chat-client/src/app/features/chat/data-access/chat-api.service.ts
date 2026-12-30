import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';

import { API_BASE_URL } from '../../../core/config/api.config';

import {
    ChatSession,
    ChatMessage,
    ChatSettings,
    UpdateChatSettingsRequest
} from '../models/chat.models';

@Injectable({
    providedIn: 'root'
})
export class ChatApiService {
    private readonly http = inject(HttpClient);

    private readonly sessionsUrl = `${API_BASE_URL}/chat-sessions`;
    private readonly settingsUrl = `${API_BASE_URL}/chat-settings`;

    getMySession(): Observable<ChatSession | null> {
        return this.http.get<ChatSession | null>(
            `${this.sessionsUrl}/me`
        );
    }

    openSession(): Observable<ChatSession> {
        return this.http.post<ChatSession>(
            this.sessionsUrl,
            {}
        );
    }

    getMessages(sessionId: string): Observable<ChatMessage[]> {
        const params = new HttpParams()
            .set('page', '1')
            .set('pageSize', '100');

        return this.http.get<ChatMessage[]>(
            `${this.sessionsUrl}/${sessionId}/messages`,
            { params }
        );
    }

    getSettings(): Observable<ChatSettings> {
        return this.http.get<ChatSettings>(
            this.settingsUrl
        );
    }

    updateSettings(
        request: UpdateChatSettingsRequest
    ): Observable<ChatSettings> {
        return this.http.put<ChatSettings>(
            this.settingsUrl,
            request
        );
    }
}
import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';

import { API_BASE_URL } from '../../../core/config/api.config';

import {
    ChatSession,
    ChatMessage
} from '../../chat/models/chat.models';

@Injectable({
    providedIn: 'root'
})
export class ChatSessionApiService {
    private readonly http = inject(HttpClient);

    private readonly baseUrl = `${API_BASE_URL}/chat-sessions`;

    getOpenSessions(): Observable<ChatSession[]> {
        return this.http.get<ChatSession[]>(this.baseUrl);
    }

    assignToMe(sessionId: string): Observable<ChatSession> {
        return this.http.put<ChatSession>(
            `${this.baseUrl}/${sessionId}/assign`,
            {}
        );
    }

    closeSession(sessionId: string): Observable<ChatSession> {
        return this.http.put<ChatSession>(
            `${this.baseUrl}/${sessionId}/close`,
            {}
        );
    }

    getMessages(sessionId: string): Observable<ChatMessage[]> {
        const params = new HttpParams()
            .set('page', '1')
            .set('pageSize', '100');

        return this.http.get<ChatMessage[]>(
            `${this.baseUrl}/${sessionId}/messages`,
            { params }
        );
    }
}
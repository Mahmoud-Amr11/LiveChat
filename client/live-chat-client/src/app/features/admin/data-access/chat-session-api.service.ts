
import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

import { API_BASE_URL } from '../../../core/config/api.config';
import { ChatSession } from '../models/chat-session.models';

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
}

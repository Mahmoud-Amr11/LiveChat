import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

import { API_BASE_URL } from '../../../core/config/api.config';

import {
    AttachmentUploadType,
    ChatMessage
} from '../models/chat.models';

@Injectable({
    providedIn: 'root'
})
export class ChatAttachmentApiService {

    private readonly http = inject(HttpClient);

    private readonly baseUrl = API_BASE_URL;

    upload(
        chatSessionId: string,
        file: File,
        attachmentType: AttachmentUploadType,
        durationSeconds?: number
    ): Observable<ChatMessage> {

        const formData = new FormData();

        formData.append('file', file, file.name);
        formData.append(
            'attachmentType',
            attachmentType.toString()
        );

        if (
            attachmentType === AttachmentUploadType.Voice &&
            durationSeconds !== undefined
        ) {
            formData.append(
                'durationSeconds',
                Math.max(1, Math.round(durationSeconds)).toString()
            );
        }

        return this.http.post<ChatMessage>(
            `${this.baseUrl}/chat-sessions/${chatSessionId}/attachments`,
            formData
        );
    }

    download(attachmentId: string): Observable<Blob> {

        return this.http.get(
            `${this.baseUrl}/chat-attachments/${attachmentId}`,
            {
                responseType: 'blob'
            }
        );
    }
}
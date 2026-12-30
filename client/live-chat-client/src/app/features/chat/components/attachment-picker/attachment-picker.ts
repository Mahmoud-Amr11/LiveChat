import { Component, inject, input, signal } from '@angular/core';

import { ChatAttachmentApiService } from '../../data-access/chat-attachment-api.service';
import { AttachmentUploadType } from '../../models/chat.models';

const IMAGES = ['jpg', 'jpeg', 'png', 'gif', 'webp'];
const DOCUMENTS = ['pdf', 'txt', 'doc', 'docx', 'xls', 'xlsx', 'csv'];

@Component({
  selector: 'app-attachment-picker',
  template: `
    <input #fileInput type="file" hidden [accept]="accept" (change)="onFileSelected($event)" />

    <button type="button" (click)="fileInput.click()" [disabled]="disabled() || uploading()">
      {{ uploading() ? 'Uploading...' : 'Attach file' }}
    </button>

    @if (error()) {
      <small role="alert">{{ error() }}</small>
    }
  `
})
export class AttachmentPicker {
  private readonly api = inject(ChatAttachmentApiService);

  readonly sessionId = input.required<string>();
  readonly disabled = input(false);

  readonly uploading = signal(false);
  readonly error = signal<string | null>(null);

  readonly accept = [...IMAGES, ...DOCUMENTS].map(ext => `.${ext}`).join(',');

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';

    if (!file) {
      return;
    }

    const extension = file.name.split('.').pop()?.toLowerCase() ?? '';

    if (![...IMAGES, ...DOCUMENTS].includes(extension)) {
      this.error.set('This file type is not allowed.');
      return;
    }

    if (file.size > 10 * 1024 * 1024) {
      this.error.set('File size cannot exceed 10 MB.');
      return;
    }

    const type = IMAGES.includes(extension)
      ? AttachmentUploadType.Image
      : AttachmentUploadType.Document;

    this.error.set(null);
    this.uploading.set(true);

    this.api.upload(this.sessionId(), file, type).subscribe({
      next: () => this.uploading.set(false),
      error: () => {
        this.error.set('Upload failed.');
        this.uploading.set(false);
      }
    });
  }
}
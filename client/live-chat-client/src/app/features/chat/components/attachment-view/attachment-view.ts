import { Component, DestroyRef, OnInit, inject, input, signal } from '@angular/core';

import { ChatAttachmentApiService } from '../../data-access/chat-attachment-api.service';
import { ChatAttachment } from '../../models/chat.models';

@Component({
  selector: 'app-attachment-view',
  template: `
    @if (attachment().attachmentType === 'Image' && url()) {
      <img [src]="url()" [alt]="attachment().originalFileName" style="max-width: 240px; display: block" />
    }

    @if (attachment().attachmentType === 'Voice' && url()) {
      <audio controls [src]="url()"></audio>
    }

    @if (url()) {
      <a [href]="url()" [download]="attachment().originalFileName" style="text-decoration: underline">
        {{ attachment().originalFileName }}
      </a>
    } @else {
      <span>{{ failed() ? 'Could not load file' : 'Loading file...' }}</span>
    }
  `
})
export class AttachmentView implements OnInit {
  private readonly api = inject(ChatAttachmentApiService);
  private readonly destroyRef = inject(DestroyRef);

  readonly attachment = input.required<ChatAttachment>();

  readonly url = signal<string | null>(null);
  readonly failed = signal(false);

  ngOnInit(): void {
    const subscription = this.api.download(this.attachment().id).subscribe({
      next: blob => this.url.set(URL.createObjectURL(blob)),
      error: () => this.failed.set(true)
    });

    this.destroyRef.onDestroy(() => {
      subscription.unsubscribe();
      const url = this.url();
      if (url) {
        URL.revokeObjectURL(url);
      }
    });
  }
}

import {
  Component,
  DestroyRef,
  OnInit,
  inject
} from '@angular/core';

import { Router, RouterOutlet, NavigationEnd } from '@angular/router';
import { filter } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

import { TokenStorageService } from './core/services/token-storage.service';
import { ChatRealtimeService } from './core/services/chat-realtime.service';

@Component({
  imports: [RouterOutlet],
  selector: 'app-root',
  styleUrl: './app.scss',
  templateUrl: './app.html'
})
export class App implements OnInit {
  private readonly router = inject(Router);
  private readonly tokenStorage = inject(TokenStorageService);
  private readonly realtime = inject(ChatRealtimeService);
  private readonly destroyRef = inject(DestroyRef);

  ngOnInit(): void {
    // Support an already authenticated user after page refresh.
    this.connectIfAuthenticated();

    // Start SignalR after successful Login/Register navigation.
    this.router.events
      .pipe(
        filter(event => event instanceof NavigationEnd),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe(() => {
        this.connectIfAuthenticated();
      });
  }

  private connectIfAuthenticated(): void {
    if (!this.tokenStorage.hasToken()) {
      return;
    }

    void this.realtime.connect().catch(error => {
      console.error(
        'Unable to establish SignalR presence connection:',
        error
      );
    });
  }
}

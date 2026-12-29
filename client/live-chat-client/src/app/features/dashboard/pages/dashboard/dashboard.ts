
import { Component, inject } from '@angular/core';
import { Router } from '@angular/router';

import { TokenStorageService } from '../../../../core/services/token-storage.service';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  template: `
    <main class="min-h-screen bg-slate-50 p-8">

      <div class="flex items-center justify-between">
        <div>
          <h1 class="text-3xl font-bold text-slate-900">
            Welcome to LiveChat
          </h1>

          <p class="mt-2 text-slate-600">
            You are logged in successfully.
          </p>
        </div>

        <button
          type="button"
          (click)="logout()"
          class="rounded-lg bg-red-600 px-5 py-2.5 text-sm font-semibold text-white transition hover:bg-red-700">
          Logout
        </button>
      </div>

    </main>
  `
})
export class Dashboard {

  private readonly router = inject(Router);
  private readonly tokenStorage = inject(TokenStorageService);

  logout(): void {
    // Remove the authentication data.
    this.tokenStorage.clear();

    // Redirect to login and replace the current history entry.
    this.router.navigateByUrl('/auth/login', { replaceUrl: true });
  }
}

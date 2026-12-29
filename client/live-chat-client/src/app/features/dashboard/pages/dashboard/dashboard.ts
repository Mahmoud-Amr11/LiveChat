
import { Component, inject } from '@angular/core';
import { Router } from '@angular/router';

import { TokenStorageService } from '../../../../core/services/token-storage.service';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  template: `
        <main class="min-h-screen bg-slate-50 p-8">
            <div class="mx-auto max-w-5xl">

                <header class="flex items-center justify-between rounded-xl bg-white p-6 shadow-sm">
                    <div>
                        <h1 class="text-2xl font-bold text-slate-900">
                            Welcome, {{ displayName }}
                        </h1>

                        <p class="mt-2 text-slate-600">
                            {{ isAdmin ? 'Administrator' : 'User' }} Account
                        </p>
                    </div>

                    <button
                        type="button"
                        (click)="logout()"
                        class="rounded-lg bg-red-600 px-5 py-2.5 text-sm font-semibold text-white transition hover:bg-red-700">
                        Logout
                    </button>
                </header>

                <section class="mt-6 rounded-xl border border-slate-200 bg-white p-8 shadow-sm">
                    @if (isAdmin) {
                        <h2 class="text-xl font-semibold text-slate-900">
                            Admin Dashboard
                        </h2>

                        <p class="mt-2 text-slate-600">
                            Your administrator workspace will be available here.
                        </p>
                    } @else {
                        <h2 class="text-xl font-semibold text-slate-900">
                            Live Chat
                        </h2>

                        <p class="mt-2 text-slate-600">
                            Your chat workspace will be available here.
                        </p>
                    }
                </section>

            </div>
        </main>
    `
})
export class Dashboard {
  private readonly router = inject(Router);
  private readonly tokenStorage = inject(TokenStorageService);

  private readonly auth = this.tokenStorage.getAuth();

  readonly displayName = this.auth?.displayName ?? 'User';

  readonly isAdmin = this.auth?.roles?.includes('Admin') ?? false;

  logout(): void {
    this.tokenStorage.clear();

    this.router.navigateByUrl(
      '/auth/login',
      { replaceUrl: true }
    );
  }
}

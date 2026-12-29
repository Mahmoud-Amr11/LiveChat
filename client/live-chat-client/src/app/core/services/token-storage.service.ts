
import { Injectable } from '@angular/core';
import { AuthResponse } from '../../features/auth/models/auth.models';

@Injectable({
    providedIn: 'root'
})
export class TokenStorageService {
    private readonly storageKey = 'livechat_auth';

    save(auth: AuthResponse): void {
        sessionStorage.setItem(
            this.storageKey,
            JSON.stringify(auth)
        );
    }

    getAuth(): AuthResponse | null {
        const data = sessionStorage.getItem(this.storageKey);

        if (!data) {
            return null;
        }

        try {
            return JSON.parse(data) as AuthResponse;
        } catch {
            this.clear();
            return null;
        }
    }

    hasToken(): boolean {
        const auth = this.getAuth();

        if (!auth?.accessToken || !auth.expiresAtUtc) {
            return false;
        }

        const expirationTime = new Date(auth.expiresAtUtc).getTime();

        if (
            !Number.isFinite(expirationTime) ||
            expirationTime <= Date.now()
        ) {
            this.clear();
            return false;
        }

        return true;
    }

    getAccessToken(): string | null {
        if (!this.hasToken()) {
            return null;
        }

        return this.getAuth()?.accessToken ?? null;
    }

    getHomeRoute(): string {
        if (!this.hasToken()) {
            return '/auth/login';
        }

        const roles = this.getAuth()?.roles ?? [];

        if (roles.includes('Admin')) {
            return '/admin';
        }

        if (roles.includes('User')) {
            return '/chat';
        }

        return '/auth/login';
    }

    clear(): void {
        sessionStorage.removeItem(this.storageKey);
    }
}

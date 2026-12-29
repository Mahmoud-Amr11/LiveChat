
import { Injectable } from '@angular/core';
import { AuthResponse } from '../../features/auth/models/auth.models';

@Injectable({
    providedIn: 'root'
})
export class TokenStorageService {

    private readonly storageKey = 'livechat_auth';

    // Save authentication response
    save(auth: AuthResponse): void {
        sessionStorage.setItem(
            this.storageKey,
            JSON.stringify(auth)
        );
    }

    // Get authentication response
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

    // Check whether token is valid and not expired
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

    // Get valid access token only
    getAccessToken(): string | null {
        if (!this.hasToken()) {
            return null;
        }

        return this.getAuth()?.accessToken ?? null;
    }

    // Clear authentication data
    clear(): void {
        sessionStorage.removeItem(this.storageKey);
    }
}

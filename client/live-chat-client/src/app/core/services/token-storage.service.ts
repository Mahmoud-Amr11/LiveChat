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

    // Get access token only
    getAccessToken(): string | null {
        return this.getAuth()?.accessToken ?? null;
    }

    // Clear authentication data
    clear(): void {
        sessionStorage.removeItem(this.storageKey);
    }

    // Check whether token exists
    hasToken(): boolean {
        return this.getAccessToken() !== null;
    }
}
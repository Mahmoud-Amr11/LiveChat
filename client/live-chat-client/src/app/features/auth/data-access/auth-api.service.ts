import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

import { API_BASE_URL } from '../../../core/config/api.config';

import {
    RegisterRequest,
    LoginRequest,
    AuthResponse
} from '../models/auth.models';

@Injectable({
    providedIn: 'root'
})
export class AuthApiService {

    private readonly http = inject(HttpClient);

    private readonly baseUrl = `${API_BASE_URL}/auth`;

    // Register
    register(request: RegisterRequest): Observable<AuthResponse> {

        return this.http.post<AuthResponse>(
            `${this.baseUrl}/register`,
            request
        );
    }

    // Login
    login(request: LoginRequest): Observable<AuthResponse> {

        return this.http.post<AuthResponse>(
            `${this.baseUrl}/login`,
            request
        );
    }
}
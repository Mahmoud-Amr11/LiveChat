// Register Request
export interface RegisterRequest {
    displayName: string;
    email: string;
    password: string;
}

// Login Request
export interface LoginRequest {
    email: string;
    password: string;
}

// Authentication Response
export interface AuthResponse {
    userId: string;
    displayName: string;
    email: string;
    accessToken: string;
    expiresAtUtc: string;
    roles: string[];
}

// API Error Response
export interface ApiErrorResponse {
    errors: string[];
}
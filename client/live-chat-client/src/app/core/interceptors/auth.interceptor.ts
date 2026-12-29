
import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';

import { TokenStorageService } from '../services/token-storage.service';
import { API_BASE_URL } from '../config/api.config';

export const authInterceptor: HttpInterceptorFn = (req, next) => {

    const tokenStorage = inject(TokenStorageService);
    const token = tokenStorage.getAccessToken();

    // Do not attach the token if it does not exist.
    if (!token) {
        return next(req);
    }

    // Attach the token only to requests sent to our backend API.
    const isApiRequest =
        req.url === API_BASE_URL ||
        req.url.startsWith(`${API_BASE_URL}/`);

    if (!isApiRequest) {
        return next(req);
    }

    // Clone the request and add the Authorization header.
    const authRequest = req.clone({
        setHeaders: {
            Authorization: `Bearer ${token}`
        }
    });

    return next(authRequest);
};


import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { TokenStorageService } from '../services/token-storage.service';

export const authGuard: CanActivateFn = () => {

    const tokenStorage = inject(TokenStorageService);
    const router = inject(Router);

    // Check whether an access token exists.
    if (tokenStorage.hasToken()) {
        return true;
    }

    // Redirect unauthenticated users to the login page.
    return router.createUrlTree(['/auth/login']);
};

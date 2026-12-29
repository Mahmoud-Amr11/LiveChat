
import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { TokenStorageService } from '../services/token-storage.service';

export const roleGuard = (allowedRoles: string[]): CanActivateFn => {

    return () => {
        const tokenStorage = inject(TokenStorageService);
        const router = inject(Router);

        const auth = tokenStorage.getAuth();

        // Make sure the user is authenticated.
        if (!auth?.accessToken) {
            return router.createUrlTree(['/auth/login']);
        }

        // Check whether the user has an allowed role.
        const hasAllowedRole = auth.roles?.some(role =>
            allowedRoles.includes(role)
        );

        if (hasAllowedRole) {
            return true;
        }

        // Redirect users who do not have the required role.
        return router.createUrlTree(['/dashboard']);
    };
};

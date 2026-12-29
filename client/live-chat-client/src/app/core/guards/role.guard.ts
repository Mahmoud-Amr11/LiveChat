
import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { TokenStorageService } from '../services/token-storage.service';

export const roleGuard = (allowedRoles: string[]): CanActivateFn => {
    return () => {
        const tokenStorage = inject(TokenStorageService);
        const router = inject(Router);

        if (!tokenStorage.hasToken()) {
            return router.createUrlTree(['/auth/login']);
        }

        const auth = tokenStorage.getAuth();

        if (!auth) {
            return router.createUrlTree(['/auth/login']);
        }

        const roles = auth.roles ?? [];

        const hasAllowedRole = roles.some(role =>
            allowedRoles.includes(role)
        );

        if (hasAllowedRole) {
            return true;
        }

        // Redirect authenticated users to their own area.
        if (roles.includes('Admin')) {
            return router.createUrlTree(['/admin']);
        }

        if (roles.includes('User')) {
            return router.createUrlTree(['/chat']);
        }

        return router.createUrlTree(['/auth/login']);
    };
};

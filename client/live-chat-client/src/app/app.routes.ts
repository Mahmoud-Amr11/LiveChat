
import { Routes } from '@angular/router';

import { authGuard } from './core/guards/auth.guard';
import { roleGuard } from './core/guards/role.guard';

const dashboardComponent = () =>
    import('./features/dashboard/pages/dashboard/dashboard')
        .then(m => m.Dashboard);

export const routes: Routes = [
    {
        path: 'auth',
        loadChildren: () =>
            import('./features/auth/auth.routes')
                .then(m => m.AUTH_ROUTES)
    },

    {
        path: 'admin',
        canActivate: [
            authGuard,
            roleGuard(['Admin'])
        ],
        loadComponent: () =>
            import('./features/admin/pages/admin-dashboard/admin-dashboard')
                .then(m => m.AdminDashboard),
        title: 'Admin Dashboard'
    },

    {
        path: 'chat',
        canActivate: [
            authGuard,
            roleGuard(['User'])
        ],
        loadComponent: () =>
            import('./features/chat/pages/user-chat/user-chat')
                .then(m => m.UserChat),
        title: 'Live Chat'
    },

    {
        path: 'dashboard',
        canActivate: [authGuard],
        loadComponent: dashboardComponent
    },

    {
        path: '',
        pathMatch: 'full',
        redirectTo: 'auth/login'
    },

    {
        path: '**',
        redirectTo: 'auth/login'
    }
];


import { Component, inject, signal } from '@angular/core';

import {
  FormBuilder,
  ReactiveFormsModule,
  Validators
} from '@angular/forms';

import { Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';

import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';

import { AuthApiService } from '../../data-access/auth-api.service';
import { TokenStorageService } from '../../../../core/services/token-storage.service';

@Component({
  selector: 'app-login',
  standalone: true,

  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatFormFieldModule,
    MatInputModule
  ],

  templateUrl: './login.html',
  styleUrl: './login.scss'
})
export class Login {

  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);
  private readonly authApi = inject(AuthApiService);
  private readonly tokenStorage = inject(TokenStorageService);

  readonly isPasswordVisible = signal(false);
  readonly isSubmitting = signal(false);
  readonly errorMessage = signal<string | null>(null);
  readonly successMessage = signal<string | null>(null);

  readonly loginForm = this.fb.nonNullable.group({
    email: [
      '',
      [
        Validators.required,
        Validators.email,
        Validators.maxLength(256)
      ]
    ],

    password: [
      '',
      [
        Validators.required,
        Validators.maxLength(100)
      ]
    ]
  });

  togglePasswordVisibility(): void {
    this.isPasswordVisible.update(value => !value);
  }

  onSubmit(): void {

    if (this.loginForm.invalid) {
      this.loginForm.markAllAsTouched();
      return;
    }

    if (this.isSubmitting()) {
      return;
    }

    this.isSubmitting.set(true);
    this.errorMessage.set(null);
    this.successMessage.set(null);

    const request = this.loginForm.getRawValue();

    this.authApi.login(request).subscribe({

      next: (response) => {

        // Save authentication data.
        this.tokenStorage.save(response);

        this.isSubmitting.set(false);

        // Read user roles.
        const roles = (response.roles ?? []).map(role =>
          role.trim().toLowerCase()
        );

        // Determine destination based on role.
        let targetRoute: string;

        if (roles.includes('admin')) {
          targetRoute = '/admin';
        } else if (roles.includes('user')) {
          targetRoute = '/chat';
        } else {
          console.error('Unsupported account roles:', response.roles);

          this.errorMessage.set(
            'Login succeeded, but no supported account role was returned.'
          );

          return;
        }

        this.successMessage.set('Login successful.');

        console.log('Login roles:', response.roles);
        console.log('Redirecting to:', targetRoute);

        // Navigate to the correct page.
        this.router.navigateByUrl(targetRoute, {
          replaceUrl: true
        }).then(navigated => {

          if (!navigated) {
            console.error('Navigation was blocked:', targetRoute);

            this.errorMessage.set(
              'Login succeeded, but navigation was blocked. Check route guards.'
            );
          }

        });

      },

      error: (error: HttpErrorResponse) => {

        this.errorMessage.set(
          this.getErrorMessage(error)
        );

        this.isSubmitting.set(false);

      }

    });
  }

  private getErrorMessage(error: HttpErrorResponse): string {

    const body = error.error as
      | { errors?: unknown; Errors?: unknown }
      | null;

    const errors = body?.errors ?? body?.Errors;

    if (Array.isArray(errors) && errors.every(
      item => typeof item === 'string'
    )) {
      return errors.join(' ');
    }

    if (error.status === 0) {
      return 'Unable to connect to the server. Please try again.';
    }

    if (error.status === 401) {
      return 'Invalid email or password.';
    }

    return 'Something went wrong. Please try again.';
  }

}

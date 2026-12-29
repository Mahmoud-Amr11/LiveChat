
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

  // Login Form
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

  // Toggle Password Visibility
  togglePasswordVisibility(): void {
    this.isPasswordVisible.update(value => !value);
  }

  // Login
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

        // Store JWT and user information
        this.tokenStorage.save(response);

        this.successMessage.set('Login successful.');

        this.isSubmitting.set(false);

        // Navigate to Dashboard after successful login
        this.router.navigate(['/dashboard']);

      },

      error: (error: HttpErrorResponse) => {

        this.errorMessage.set(
          this.getErrorMessage(error)
        );

        this.isSubmitting.set(false);

      }

    });

  }

  // Handle API Errors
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

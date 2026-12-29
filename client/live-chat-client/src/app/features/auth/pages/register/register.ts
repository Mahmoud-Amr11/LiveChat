
import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import {
  AbstractControl,
  FormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  ValidatorFn,
  Validators
} from '@angular/forms';

import { Router, RouterLink } from '@angular/router';

import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';

import { AuthApiService } from '../../data-access/auth-api.service';
import { TokenStorageService } from '../../../../core/services/token-storage.service';

// Confirm Password Validator
const passwordsMatchValidator: ValidatorFn = (
  control: AbstractControl
): ValidationErrors | null => {

  const password = control.get('password')?.value;
  const confirmPassword = control.get('confirmPassword')?.value;

  if (!password || !confirmPassword) {
    return null;
  }

  return password === confirmPassword
    ? null
    : { passwordMismatch: true };
};

@Component({
  selector: 'app-register',
  standalone: true,

  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatFormFieldModule,
    MatInputModule
  ],

  templateUrl: './register.html',
  styleUrl: './register.scss'
})
export class Register {

  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);
  private readonly authApi = inject(AuthApiService);
  private readonly tokenStorage = inject(TokenStorageService);

  readonly isPasswordVisible = signal(false);
  readonly isConfirmPasswordVisible = signal(false);

  readonly isSubmitting = signal(false);
  readonly errorMessage = signal<string | null>(null);
  readonly successMessage = signal<string | null>(null);

  readonly registerForm = this.fb.nonNullable.group(
    {
      displayName: [
        '',
        [
          Validators.required,
          Validators.minLength(2),
          Validators.maxLength(150),
          Validators.pattern(
            /^[\p{L}\p{M}]+(?:[ '\u2019-][\p{L}\p{M}]+)*$/u
          )
        ]
      ],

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
          Validators.minLength(8),
          Validators.maxLength(100)
        ]
      ],

      confirmPassword: [
        '',
        [
          Validators.required
        ]
      ]
    },
    {
      validators: passwordsMatchValidator
    }
  );

  togglePasswordVisibility(): void {
    this.isPasswordVisible.update(value => !value);
  }

  toggleConfirmPasswordVisibility(): void {
    this.isConfirmPasswordVisible.update(value => !value);
  }

  onSubmit(): void {

    // 1. Validate the form
    if (this.registerForm.invalid) {
      this.registerForm.markAllAsTouched();
      return;
    }

    // 2. Prevent multiple submissions
    if (this.isSubmitting()) {
      return;
    }

    this.isSubmitting.set(true);
    this.errorMessage.set(null);
    this.successMessage.set(null);

    // 3. Get the required registration data
    const { displayName, email, password } =
      this.registerForm.getRawValue();

    // 4. Send registration request to the backend
    this.authApi.register({
      displayName,
      email,
      password
    }).subscribe({

      next: (response) => {

        // 5. Save the authentication response
        this.tokenStorage.save(response);

        this.successMessage.set('Account created successfully.');
        this.isSubmitting.set(false);

        // 6. Navigate to Dashboard after successful registration
        this.router.navigateByUrl(
          this.tokenStorage.getHomeRoute(),
          { replaceUrl: true }
        );
      },

      error: (error: HttpErrorResponse) => {

        // 7. Handle backend errors
        this.errorMessage.set(this.getErrorMessage(error));

        this.isSubmitting.set(false);
      }

    });
  }

  private getErrorMessage(error: HttpErrorResponse): string {

    const errors = error.error?.errors ?? error.error?.Errors;

    if (Array.isArray(errors)) {
      return errors.join(' ');
    }

    if (errors && typeof errors === 'object') {
      const messages = Object.values(
        errors as Record<string, unknown>
      )
        .flatMap(value => Array.isArray(value) ? value : [value])
        .filter((value): value is string => typeof value === 'string');

      if (messages.length > 0) {
        return messages.join(' ');
      }
    }

    const message =
      error.error?.message ??
      error.error?.Message ??
      error.error?.title;

    if (typeof message === 'string' && message.trim()) {
      return message;
    }

    if (error.status === 0) {
      return 'Unable to connect to the server.';
    }

    return 'Registration failed. Please try again.';
  }
}

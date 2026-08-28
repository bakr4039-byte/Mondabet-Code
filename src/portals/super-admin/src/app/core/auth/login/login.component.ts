import { Component } from '@angular/core';
import { NgIf } from '@angular/common';
import { FormBuilder, Validators, ReactiveFormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { HttpClient } from '@angular/common/http';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { TranslateModule } from '@ngx-translate/core';
import { environment } from '../../../../environments/environment';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [
    NgIf, ReactiveFormsModule, MatCardModule, MatFormFieldModule,
    MatInputModule, MatButtonModule, TranslateModule,
  ],
  template: `
    <div class="login-wrapper">
      <mat-card style="width:360px">
        <mat-card-header>
          <mat-card-title>{{ 'auth.login' | translate }}</mat-card-title>
        </mat-card-header>
        <mat-card-content>
          <form *ngIf="!sessionToken" [formGroup]="form" (ngSubmit)="submit()">
            <mat-form-field appearance="outline" style="width:100%">
              <mat-label>{{ 'auth.username' | translate }}</mat-label>
              <input matInput formControlName="identifier" autocomplete="username" />
            </mat-form-field>
            <mat-form-field appearance="outline" style="width:100%">
              <mat-label>{{ 'auth.password' | translate }}</mat-label>
              <input matInput type="password" formControlName="password" autocomplete="current-password" />
            </mat-form-field>
            <button mat-raised-button color="primary" type="submit" [disabled]="form.invalid || loading" style="width:100%">
              {{ 'auth.sign_in' | translate }}
            </button>
            <p *ngIf="error" style="color:red;margin-top:8px">{{ error }}</p>
          </form>

          <!-- FEATURE: the backend always requires MFA after /login (it only ever
               returns a sessionToken there, never real tokens) but this screen used to
               expect accessToken directly from /login and had no OTP step at all, so
               nobody could actually sign in. -->
          <form *ngIf="sessionToken" [formGroup]="otpForm" (ngSubmit)="verifyOtp()">
            <p>{{ 'auth.otp_sent' | translate }}</p>
            <mat-form-field appearance="outline" style="width:100%">
              <mat-label>{{ 'auth.otp_code' | translate }}</mat-label>
              <input matInput formControlName="otp" autocomplete="one-time-code" />
            </mat-form-field>
            <button mat-raised-button color="primary" type="submit" [disabled]="otpForm.invalid || loading" style="width:100%">
              {{ 'auth.verify' | translate }}
            </button>
            <p *ngIf="error" style="color:red;margin-top:8px">{{ error }}</p>
          </form>
        </mat-card-content>
      </mat-card>
    </div>
  `,
  styles: [`
    .login-wrapper { display:flex; justify-content:center; align-items:center; height:100vh; background:#f5f5f5; }
  `],
})
export class LoginComponent {
  form = this.fb.group({
    identifier: ['', Validators.required],
    password: ['', Validators.required],
  });
  otpForm = this.fb.group({
    otp: ['', [Validators.required, Validators.minLength(6), Validators.maxLength(6)]],
  });
  loading = false;
  error = '';
  sessionToken: string | null = null;

  constructor(
    private fb: FormBuilder,
    private http: HttpClient,
    private router: Router,
  ) {}

  submit(): void {
    if (this.form.invalid) return;
    this.loading = true;
    this.error = '';

    this.http
      .post<{ mfaRequired: boolean; sessionToken?: string }>(`${environment.apiUrl}/auth/login`, {
        identifier: this.form.value.identifier,
        password: this.form.value.password,
        tenantCode: 'superadmin',
      })
      .subscribe({
        next: (res) => {
          this.loading = false;
          if (res.mfaRequired && res.sessionToken) {
            this.sessionToken = res.sessionToken;
          }
        },
        error: () => {
          this.loading = false;
          this.error = 'Invalid credentials';
        },
      });
  }

  verifyOtp(): void {
    if (this.otpForm.invalid || !this.sessionToken) return;
    this.loading = true;
    this.error = '';

    this.http
      // withCredentials so the backend's HttpOnly refresh-token cookie is accepted and
      // stored by the browser — the portal never reads or stores the refresh token
      // itself. Only the short-lived access token comes back in the body.
      .post<{ accessToken: string }>(
        `${environment.apiUrl}/auth/mfa/verify`,
        { sessionToken: this.sessionToken, otp: this.otpForm.value.otp },
        { withCredentials: true },
      )
      .subscribe({
        next: (res) => {
          localStorage.setItem('access_token', res.accessToken);
          this.router.navigate(['/tenants']);
        },
        error: () => {
          this.loading = false;
          this.error = 'Invalid verification code';
        },
      });
  }
}

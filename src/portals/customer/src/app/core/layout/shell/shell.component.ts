import { Component } from '@angular/core';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { HttpClient } from '@angular/common/http';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatListModule } from '@angular/material/list';
import { MatIconModule } from '@angular/material/icon';
import { MatButtonModule } from '@angular/material/button';
import { MatMenuModule } from '@angular/material/menu';
import { TranslateModule, TranslateService } from '@ngx-translate/core';
import { environment } from '../../../../environments/environment';

@Component({
  selector: 'app-shell',
  standalone: true,
  imports: [RouterOutlet, RouterLink, MatToolbarModule, MatSidenavModule, MatListModule, MatIconModule, MatButtonModule, MatMenuModule, TranslateModule],
  template: `
    <mat-sidenav-container style="height:100vh">
      <mat-sidenav mode="side" opened style="width:220px">
        <mat-toolbar color="primary" style="font-size:16px">{{ 'app.title' | translate }}</mat-toolbar>
        <mat-nav-list>
          <a mat-list-item routerLink="/employees">
            <mat-icon matListItemIcon>people</mat-icon>
            <span matListItemTitle>{{ 'nav.employees' | translate }}</span>
          </a>
          <a mat-list-item routerLink="/leaves">
            <mat-icon matListItemIcon>event_available</mat-icon>
            <span matListItemTitle>{{ 'nav.leaves' | translate }}</span>
          </a>
          <a mat-list-item routerLink="/workflow">
            <mat-icon matListItemIcon>account_tree</mat-icon>
            <span matListItemTitle>{{ 'nav.workflow' | translate }}</span>
          </a>
          <a mat-list-item routerLink="/reports">
            <mat-icon matListItemIcon>bar_chart</mat-icon>
            <span matListItemTitle>{{ 'nav.reports' | translate }}</span>
          </a>
          <a mat-list-item routerLink="/messages">
            <mat-icon matListItemIcon>message</mat-icon>
            <span matListItemTitle>{{ 'nav.messages' | translate }}</span>
          </a>
        </mat-nav-list>
      </mat-sidenav>
      <mat-sidenav-content>
        <mat-toolbar color="primary">
          <span style="flex:1"></span>
          <button mat-icon-button [matMenuTriggerFor]="langMenu"><mat-icon>language</mat-icon></button>
          <mat-menu #langMenu>
            <button mat-menu-item (click)="setLang('ar')">عربي</button>
            <button mat-menu-item (click)="setLang('en')">English</button>
            <button mat-menu-item (click)="setLang('ur')">اردو</button>
          </mat-menu>
          <button mat-icon-button (click)="logout()"><mat-icon>logout</mat-icon></button>
        </mat-toolbar>
        <div style="padding:24px"><router-outlet /></div>
      </mat-sidenav-content>
    </mat-sidenav-container>
  `,
})
export class ShellComponent {
  constructor(
    private translate: TranslateService,
    private router: Router,
    private http: HttpClient,
  ) {}

  setLang(lang: string): void {
    this.translate.use(lang);
    localStorage.setItem('lang', lang);
    document.documentElement.dir = lang === 'ar' || lang === 'ur' ? 'rtl' : 'ltr';
  }

  logout(): void {
    // BUG FIX: this used to only clear localStorage — the backend never learned the
    // session ended, so the refresh token stayed valid and could still be used to mint
    // new access tokens after "logout". We now explicitly revoke it server-side.
    //
    // SECURITY IMPROVEMENT: the refresh token itself is no longer read from
    // localStorage — it lives only in the HttpOnly cookie the backend set at login,
    // which the browser attaches automatically. `withCredentials: true` is required for
    // that cookie to actually be sent; the backend reads it directly (see
    // AuthEndpoints.cs) and clears it in the response.
    this.http
      .post(`${environment.apiUrl}/auth/logout`, {}, { withCredentials: true })
      .subscribe({
        complete: () => this.finishLogout(),
        error: () => this.finishLogout(),
      });
  }

  private finishLogout(): void {
    localStorage.removeItem('access_token');
    this.router.navigate(['/login']);
  }
}

import { Component, inject, signal, PLATFORM_ID, ChangeDetectionStrategy } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { RouterLink } from '@angular/router';
import { AnalyticsService, COOKIE_CONSENT_KEY } from '../../services/analytics.service';

@Component({
  selector: 'app-cookie-banner',
  imports: [RouterLink],
  templateUrl: './cookie-banner.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './cookie-banner.component.scss',
})
export class CookieBannerComponent {
  private readonly platformId = inject(PLATFORM_ID);
  private readonly analytics = inject(AnalyticsService);
  readonly visible = signal(false);

  constructor() {
    if (isPlatformBrowser(this.platformId)) {
      const consent = localStorage.getItem(COOKIE_CONSENT_KEY);
      if (!consent) {
        this.visible.set(true);
      }
    }
  }

  acceptAll(): void {
    this.savePreference('all');
  }

  acceptEssential(): void {
    this.savePreference('essential');
  }

  private savePreference(level: string): void {
    if (isPlatformBrowser(this.platformId)) {
      localStorage.setItem(COOKIE_CONSENT_KEY, level);
    }
    // Analytics waits for consent, so start it now rather than on the next visit.
    if (level === 'all') {
      this.analytics.loadTrackers();
    }
    this.visible.set(false);
  }
}

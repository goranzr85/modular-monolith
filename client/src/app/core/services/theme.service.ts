import { DestroyRef, Injectable, computed, effect, inject, signal } from '@angular/core';

export type Theme = 'light' | 'dark';

const STORAGE_KEY = 'theme';

function storedTheme(): Theme | null {
  const stored = localStorage.getItem(STORAGE_KEY);
  return stored === 'light' || stored === 'dark' ? stored : null;
}

@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly systemDark = window.matchMedia?.('(prefers-color-scheme: dark)');
  private readonly systemTheme = signal<Theme>(this.systemDark?.matches ? 'dark' : 'light');
  private readonly chosenTheme = signal<Theme | null>(storedTheme());

  readonly theme = computed<Theme>(() => this.chosenTheme() ?? this.systemTheme());

  constructor() {
    const follow = (event: MediaQueryListEvent) =>
      this.systemTheme.set(event.matches ? 'dark' : 'light');
    this.systemDark?.addEventListener('change', follow);
    inject(DestroyRef).onDestroy(() => this.systemDark?.removeEventListener('change', follow));

    effect(() => {
      const theme = this.theme();
      document.documentElement.classList.toggle('dark', theme === 'dark');
      document.documentElement.classList.toggle('light', theme === 'light');
    });
  }

  toggle(): void {
    this.set(this.theme() === 'dark' ? 'light' : 'dark');
  }

  set(theme: Theme): void {
    this.chosenTheme.set(theme);
    localStorage.setItem(STORAGE_KEY, theme);
  }
}

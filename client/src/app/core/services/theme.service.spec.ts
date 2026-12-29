import { TestBed } from '@angular/core/testing';
import { ThemeService } from './theme.service';

describe('ThemeService', () => {
  let changeSystem: (dark: boolean) => void;

  beforeEach(() => {
    localStorage.clear();
    vi.stubGlobal('matchMedia', () => ({
      matches: false,
      addEventListener: (_: string, listener: (event: { matches: boolean }) => void) => {
        changeSystem = (dark) => listener({ matches: dark });
      },
      removeEventListener: () => undefined,
    }));
  });

  afterEach(() => vi.unstubAllGlobals());

  it('follows the system and stores nothing until the user chooses', () => {
    const service = TestBed.inject(ThemeService);
    TestBed.tick();
    expect(service.theme()).toBe('light');

    changeSystem(true);
    TestBed.tick();

    expect(service.theme()).toBe('dark');
    expect(document.documentElement.classList.contains('dark')).toBe(true);
    expect(localStorage.getItem('theme')).toBeNull();
  });

  it('keeps the chosen theme when the system changes', () => {
    const service = TestBed.inject(ThemeService);

    service.toggle();
    changeSystem(true);
    changeSystem(false);

    expect(service.theme()).toBe('dark');
    expect(localStorage.getItem('theme')).toBe('dark');
  });

  it('starts with the stored theme', () => {
    localStorage.setItem('theme', 'dark');

    expect(TestBed.inject(ThemeService).theme()).toBe('dark');
  });
});

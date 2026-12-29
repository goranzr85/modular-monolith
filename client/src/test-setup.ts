// Newer Node versions have a localStorage of their own, which is undefined without a file and hides the one of jsdom.
const { jsdom } = globalThis as unknown as { jsdom: { window: Window } };

Object.defineProperty(globalThis, 'localStorage', {
  value: jsdom.window.localStorage,
  configurable: true,
});

/** Full-page navigations (OAuth flows leave the SPA). Wrapped so tests can watch them instead of leaving jsdom. */
export const browser = {
  go: (url: string) => window.location.assign(url),
};

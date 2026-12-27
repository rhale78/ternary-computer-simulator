import { api } from '../net/api';

/**
 * Frame rate and error reports for the server on this computer. consent.ts is the only place that may start this;
 * consent.guard.test.ts fails when something else imports it. Everything stays in memory, so stopping forgets it all.
 */
interface Report {
  kind: 'start' | 'frameRate' | 'error';
  text: string;
  value: number;
}

const FRAME_RATE_EVERY = 60_000;
const MAX_ERRORS = 20;

export function startDiagnostics(): () => void {
  let running = true;
  let frames = 0;
  let errors = 0;
  let request = 0;

  const post = (report: Report): void => {
    if (running) {
      api.post('/diagnostics', report).catch(() => undefined);
    }
  };
  const count = (): void => {
    frames++;
    request = requestAnimationFrame(count);
  };
  const failed = (event: Event): void => {
    if (++errors <= MAX_ERRORS) {
      const reason: unknown = 'reason' in event ? event.reason : 'error' in event ? event.error : null;
      post({ kind: 'error', text: reason instanceof Error ? (reason.stack ?? reason.message).slice(0, 2000) : String(reason), value: errors });
    }
  };
  const timer = setInterval(() => {
    if (document.visibilityState === 'visible') {
      post({ kind: 'frameRate', text: '', value: Math.round((frames * 1000) / FRAME_RATE_EVERY) });
    }
    frames = 0;
  }, FRAME_RATE_EVERY);

  window.addEventListener('error', failed);
  window.addEventListener('unhandledrejection', failed);
  request = requestAnimationFrame(count);
  post({ kind: 'start', text: `${innerWidth}x${innerHeight}`, value: devicePixelRatio });

  return () => {
    running = false;
    clearInterval(timer);
    cancelAnimationFrame(request);
    window.removeEventListener('error', failed);
    window.removeEventListener('unhandledrejection', failed);
  };
}

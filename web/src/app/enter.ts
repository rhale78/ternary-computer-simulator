import type { ViewId } from './navigation';

/** Views load on demand, so the first try may come too early. */
const PATIENCE = 1500;

/** Moves the keyboard into a view that has just been opened, so that nobody has to tab through the frame first. */
export function enterView(id: ViewId): void {
  const started = performance.now();
  const attempt = (): void => {
    const body = document.querySelector(`.pane[data-view="${id}"] .pane-body`);
    const target = body?.querySelector<HTMLElement>('textarea, canvas[tabindex], button:not(:disabled), input, select, [tabindex="0"]');
    if (target) {
      target.focus();
    } else if (performance.now() - started < PATIENCE) {
      requestAnimationFrame(attempt);
    }
  };
  requestAnimationFrame(attempt);
}

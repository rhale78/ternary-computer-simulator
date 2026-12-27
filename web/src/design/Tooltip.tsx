import { cloneElement, useEffect, useId, useRef, type ReactElement } from 'react';
import { place } from './place';
import './controls.css';

/** Gives any element an explanation. Controls of this folder have a `tip` property instead. */
export function Tooltip({ text, children }: { text: string; children: ReactElement<{ 'data-tip'?: string }> }) {
  return cloneElement(children, { 'data-tip': text });
}

/** Shows the data-tip of whatever is hovered or focused with the keyboard. Mounted once, by the app. */
export function TooltipLayer() {
  const id = useId();
  const layer = useRef<HTMLDivElement>(null);
  useEffect(() => {
    let owner: Element | null = null;
    let timer = 0;
    const hide = (): void => {
      clearTimeout(timer);
      if (owner) {
        owner.removeAttribute('aria-describedby');
        owner = null;
      }
      if (layer.current?.matches(':popover-open')) {
        layer.current.hidePopover();
      }
    };
    const show = (target: Element): void => {
      const text = target.getAttribute('data-tip');
      const sheet = layer.current;
      if (!text || !sheet || !target.isConnected) {
        return;
      }
      sheet.textContent = text;
      sheet.showPopover();
      place(sheet, target.getBoundingClientRect(), 6);
      if (!target.hasAttribute('aria-describedby') && target.getAttribute('aria-label') !== text) {
        target.setAttribute('aria-describedby', id);
        owner = target;
      }
    };
    let hovered: Element | null = null;
    const enter = (event: Event, wait: number): void => {
      const target = event.target instanceof Element ? event.target.closest('[data-tip]') : null;
      if (target !== hovered) {
        hide();
        hovered = target;
        if (target) {
          timer = window.setTimeout(() => show(target), wait);
        }
      }
    };
    const over = (event: Event): void => enter(event, 350);
    const focus = (event: Event): void => {
      if (event.target instanceof Element && event.target.matches(':focus-visible')) {
        enter(event, 350);
      }
    };
    const leave = (): void => {
      hovered = null;
      hide();
    };
    const key = (event: KeyboardEvent): void => {
      if (event.key === 'Escape') {
        leave();
      }
    };
    document.addEventListener('pointerover', over);
    document.addEventListener('pointerdown', hide, true);
    document.addEventListener('focusin', focus);
    document.addEventListener('focusout', leave);
    document.addEventListener('keydown', key, true);
    document.addEventListener('scroll', hide, true);
    return () => {
      hide();
      document.removeEventListener('pointerover', over);
      document.removeEventListener('pointerdown', hide, true);
      document.removeEventListener('focusin', focus);
      document.removeEventListener('focusout', leave);
      document.removeEventListener('keydown', key, true);
      document.removeEventListener('scroll', hide, true);
    };
  }, [id]);
  return <div ref={layer} id={id} role="tooltip" popover="manual" className="tooltip" />;
}

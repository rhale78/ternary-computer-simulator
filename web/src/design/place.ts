/** Puts a sheet under its anchor, or above when there is more room, always inside the window. */
export function place(sheet: HTMLElement, anchor: DOMRect, gap = 4): void {
  const margin = 8;
  const { offsetWidth: width, scrollHeight: height } = sheet;
  const below = innerHeight - anchor.bottom - gap - margin;
  const above = anchor.top - gap - margin;
  const under = height <= below || below >= above;
  sheet.style.maxHeight = `${under ? below : above}px`;
  sheet.style.left = `${Math.max(margin, Math.min(anchor.left, innerWidth - width - margin))}px`;
  sheet.style.top = `${under ? anchor.bottom + gap : Math.max(margin, anchor.top - gap - Math.min(height, above))}px`;
}

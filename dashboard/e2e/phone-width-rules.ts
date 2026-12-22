// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

// The phone rules a page is measured against. Rules a to c fail the test; d and e are reported for follow-up.
export type PhoneRule = 'a-wider' | 'b-tall-header' | 'c-empty-bar' | 'd-narrow-search' | 'e-cut-control';

export type PhoneFinding = {
  rule: PhoneRule;
  // The measured numbers, in CSS pixels.
  measured: string;
  // The part that breaks the rule: its data-slot, or its tag and first classes.
  part: string;
};

// The tallest header a phone gives up: one title row and one control row (Stoney, 2026-12-22).
export const HEADER_LIMIT = 132;

// Runs inside the page (page.evaluate), so it holds every step it needs.
export function measurePhoneRules(limit: number): PhoneFinding[] {
  const screenWidth = window.innerWidth;
  const main = document.querySelector('main');
  const findings: PhoneFinding[] = [];

  if (main === null)
    return findings;

  const describe = (element: Element): string => {
    const slot = element.parentElement?.closest('[data-slot]')?.getAttribute('data-slot');
    const name = element.getAttribute('aria-label') ?? element.textContent ?? '';
    const own = `${element.tagName.toLowerCase()} "${name.trim().slice(0, 30)}"`;

    return slot === undefined
      ? own
      : `${slot} > ${own}`;
  };

  const shown = (element: Element): boolean => {
    const box = element.getBoundingClientRect();
    const style = getComputedStyle(element);

    return box.width > 2 &&
      box.height > 2 &&
      style.visibility !== 'hidden' &&
      Number(style.opacity) > 0;
  };

  // A part past the screen edge is fine inside a card that cuts it or a short strip that scrolls sideways (tabs).
  // The page's own scroll body and main do not count: past them the page is wider than the screen.
  const clippedInside = (element: Element): boolean => {
    let parent = element.parentElement;

    for (; parent !== main && parent !== null; parent = parent.parentElement) {
      const overflow = getComputedStyle(parent).overflowX;
      const box = parent.getBoundingClientRect();
      const cuts = overflow === 'hidden' || overflow === 'clip';
      const strip = overflow !== 'visible' && box.height < 200;

      if ((cuts || strip) && box.left >= -1 && box.right <= screenWidth + 1)
        return true;
    }

    return false;
  };

  const footer = document.querySelector('[data-slot="frame-action-footer"]');
  const footerParts = footer === null
    ? []
    : [...footer.querySelectorAll('*')];
  const all = [...main.querySelectorAll('*')].concat(footerParts).filter(shown);

  const outside = all.filter((element) => {
    const box = element.getBoundingClientRect();

    return (box.right > screenWidth + 1 || box.left < -1) && !clippedInside(element);
  });

  if (outside.length > 0) {
    const widest = outside.reduce((wide, element) =>
      element.getBoundingClientRect().right > wide.getBoundingClientRect().right
        ? element
        : wide);

    findings.push({
      rule: 'a-wider',
      measured: `right edge ${Math.round(widest.getBoundingClientRect().right)} of ${screenWidth}`,
      part: describe(widest),
    });
  }

  const header = main.querySelector('header');
  const headerHeight = header?.getBoundingClientRect().height ?? 0;

  if (header !== null && headerHeight > limit) {
    findings.push({
      rule: 'b-tall-header',
      measured: `header ${Math.round(headerHeight)} of ${limit}`,
      part: describe(header),
    });
  }

  const bars = [...main.querySelectorAll('[data-slot="page-bar"], [role="toolbar"]')];

  for (const bar of bars) {
    const filled = [...bar.querySelectorAll('*')].some(shown) || (bar.textContent ?? '').trim() !== '';

    if (shown(bar) && !filled) {
      findings.push({
        rule: 'c-empty-bar',
        measured: `bar ${Math.round(bar.getBoundingClientRect().height)} high, nothing in it`,
        part: describe(bar),
      });
    }
  }

  const sameRow = (field: Element, other: Element): boolean => {
    const fieldBox = field.getBoundingClientRect();
    const otherBox = other.getBoundingClientRect();
    const bottom = Math.min(fieldBox.bottom, otherBox.bottom);
    const top = Math.max(fieldBox.top, otherBox.top);

    return bottom - top > fieldBox.height / 2;
  };

  for (const field of main.querySelectorAll('[data-slot="search-field"]')) {
    const bar = field.parentElement?.closest('header, [data-slot="page-bar"], [role="toolbar"]');

    if (!bar || !shown(field)) continue;

    const neighbors = [...bar.querySelectorAll('button, a, input, select, h1, h2, h3, p, label')]
      .filter((other) => shown(other) && !field.contains(other) && sameRow(field, other));
    const style = getComputedStyle(bar);
    const room = bar.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight);
    const width = field.getBoundingClientRect().width;

    if (neighbors.length === 0 && width < room * 0.8) {
      findings.push({
        rule: 'd-narrow-search',
        measured: `search ${Math.round(width)} of ${Math.round(room)}`,
        part: describe(bar),
      });
    }
  }

  const controlSelector = 'button, a[href], input, select, textarea, [role="switch"], [role="tab"]';
  const controls = [...main.querySelectorAll(controlSelector)].filter(shown);

  const cutBy = (control: Element): Element | undefined => {
    const box = control.getBoundingClientRect();

    for (let parent = control.parentElement; parent !== null; parent = parent.parentElement) {
      const style = getComputedStyle(parent);
      const clips = style.overflowX === 'hidden' || style.overflowX === 'clip';
      const frame = parent.getBoundingClientRect();

      if (clips && (box.right > frame.right + 1 || box.left < frame.left - 1))
        return parent;
    }

    return undefined;
  };

  for (const control of controls) {
    const cutter = cutBy(control);

    if (cutter !== undefined) {
      findings.push({
        rule: 'e-cut-control',
        measured: `control ${Math.round(control.getBoundingClientRect().width)} wide, cut at its frame`,
        part: describe(control),
      });
    }
  }

  const overlapArea = (first: DOMRect, second: DOMRect): number => {
    const width = Math.min(first.right, second.right) - Math.max(first.left, second.left);
    const height = Math.min(first.bottom, second.bottom) - Math.max(first.top, second.top);

    return Math.max(0, width) * Math.max(0, height);
  };

  controls.forEach((control, i) => {
    for (const other of controls.slice(i + 1)) {
      const nested = control.contains(other) || other.contains(control);
      const first = control.getBoundingClientRect();
      const second = other.getBoundingClientRect();
      const smaller = Math.min(first.width * first.height, second.width * second.height);

      if (!nested && overlapArea(first, second) > smaller * 0.25) {
        findings.push({
          rule: 'e-cut-control',
          measured: `controls overlap ${Math.round(overlapArea(first, second))} px²`,
          part: `${describe(control)} | ${describe(other)}`,
        });
      }
    }
  });

  return findings;
}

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

// The phone rules a page is measured against. Every rule but d fails the test; d is reported for follow-up.
export type PhoneRule =
  | 'a-wider' |
  'b-tall-header' |
  'c-empty-bar' |
  'd-narrow-search' |
  'e-cut-control' |
  'f-covered-text' |
  'g-squeezed-text';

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
  // Text of more than one word reads normally from this width on.
  const narrowText = 80;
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

    // checkVisibility also sees a closed part that keeps its layout (hidden="until-found", a collapsible).
    return box.width > 2 &&
      box.height > 2 &&
      style.visibility !== 'hidden' &&
      Number(style.opacity) > 0 &&
      element.checkVisibility();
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

  // A strip that scrolls sideways shows that it hides more: its cut edge fades, or it draws a scrollbar.
  const showsSwipe = (strip: Element): boolean => {
    const style = getComputedStyle(strip);
    const borders = parseFloat(style.borderTopWidth) + parseFloat(style.borderBottomWidth);
    const scrollbar = strip.getBoundingClientRect().height - strip.clientHeight - borders > 1;

    return style.maskImage !== 'none' || scrollbar;
  };

  // A control past the edge of a sideways strip is one swipe away when the strip shows it; a strip without that
  // cue, or a frame that only cuts, hides it.
  const cutBy = (control: Element): Element | undefined => {
    const box = control.getBoundingClientRect();

    for (let parent = control.parentElement; parent !== null; parent = parent.parentElement) {
      const style = getComputedStyle(parent);
      const clips = style.overflowX === 'hidden' || style.overflowX === 'clip';
      const scrolls = style.overflowX === 'auto' || style.overflowX === 'scroll';
      const frame = parent.getBoundingClientRect();
      const past = box.right > frame.right + 1 || box.left < frame.left - 1;

      if (scrolls)
        return past && !showsSwipe(parent)
          ? parent
          : undefined;

      if (clips && past)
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

  // A sticky or fixed bar (the save footer) floats over the page, and the page scrolls on under it by design.
  const floats = (control: Element): boolean => {
    const layers = new Set(['sticky', 'fixed']);
    let part: Element | null = control;

    while (part !== null && part !== main) {
      if (layers.has(getComputedStyle(part).position))
        return true;

      part = part.parentElement;
    }

    return false;
  };

  // The part of a control its scrolling and cutting frames still show: a feed row scrolled out of its list sits
  // under the header in layout, but no one can see or touch it there.
  const seenBox = (control: Element): DOMRect => {
    const box = control.getBoundingClientRect();
    let top = box.top;
    let bottom = box.bottom;

    let parent = control.parentElement;

    for (; parent !== null && parent !== main; parent = parent.parentElement) {
      if (getComputedStyle(parent).overflowY === 'visible') continue;

      const frame = parent.getBoundingClientRect();

      top = Math.max(top, frame.top);
      bottom = Math.min(bottom, frame.bottom);
    }

    return new DOMRect(box.left, top, box.width, Math.max(0, bottom - top));
  };

  // A keyboard-only button (the menu of a chat line) lies unseen over its row and lets every touch through. A
  // disabled button lets touches through too, but it is drawn, so it still counts.
  const touchable = controls.filter((control) =>
    getComputedStyle(control).pointerEvents !== 'none' || control.matches(':disabled'));

  touchable.forEach((control, i) => {
    for (const other of touchable.slice(i + 1)) {
      if (floats(control) !== floats(other)) continue;

      const nested = control.contains(other) || other.contains(control);
      const first = seenBox(control);
      const second = seenBox(other);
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

  // A piece of text with the box of each of its lines, so a test never depends on the height of a font.
  type TextPiece = {
    element: Element;
    words: string[];
    lines: DOMRect[];
  };

  const textPieces = (root: Element): TextPiece[] => {
    const pieces: TextPiece[] = [];
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);

    while (walker.nextNode()) {
      const element = walker.currentNode.parentElement;
      const words = (walker.currentNode.textContent ?? '').trim().split(/\s+/);

      if (element === null || words[0] === '' || !shown(element)) continue;

      const range = document.createRange();

      range.selectNodeContents(walker.currentNode);

      pieces.push({
        element,
        words,
        lines: [...range.getClientRects()].filter((line) => line.width > 1),
      });
    }

    return pieces;
  };

  // What a control draws: its box when it has a fill or an edge, else only its own text and icons. A name inside a
  // sentence has a touch area larger than its text, and that area hides nothing.
  const drawnBoxes = (control: Element): DOMRect[] => {
    const style = getComputedStyle(control);
    const filled = !/^(transparent|rgba\(.*, 0\)|.*\/ 0\))$/.test(style.backgroundColor);

    const seen = seenBox(control);

    if (filled || parseFloat(style.borderTopWidth) > 0)
      return [seen];

    const range = document.createRange();

    range.selectNodeContents(control);

    return [...range.getClientRects()].filter((box) =>
      box.bottom > seen.top && box.top < seen.bottom);
  };

  const meets = (box: DOMRect, line: DOMRect, seen: DOMRect): boolean => {
    const width = Math.min(box.right, line.right) - Math.max(box.left, line.left);
    const top = Math.max(box.top, line.top, seen.top);
    const height = Math.min(box.bottom, line.bottom, seen.bottom) - top;

    return width > 3 && height > 3;
  };

  // A line without its part that a side-scrolling or cutting frame hides: a tab scrolled out of its strip is drawn
  // nowhere, so the control beside the strip does not cover it.
  const shownPart = (element: Element, line: DOMRect): DOMRect => {
    let left = line.left;
    let right = line.right;

    let frame: Element | null = element;

    for (; frame !== null && frame !== main; frame = frame.parentElement) {
      if (getComputedStyle(frame).overflowX === 'visible') continue;

      const box = frame.getBoundingClientRect();

      left = Math.max(left, box.left);
      right = Math.min(right, box.right);
    }

    return new DOMRect(left, line.top, Math.max(0, right - left), line.height);
  };

  const covers = (control: Element, piece: TextPiece): boolean => {
    if (control.contains(piece.element) || floats(control) !== floats(piece.element))
      return false;

    const seen = seenBox(piece.element);
    const lines = piece.lines.map((line) => shownPart(piece.element, line));

    return drawnBoxes(control).some((box) => lines.some((line) => meets(box, line, seen)));
  };

  // The room a text may fill: the width inside the block that holds it, which balanced lines do not use up.
  const columnWidth = (element: Element): number => {
    let block = element;

    while (getComputedStyle(block).display === 'inline' && block.parentElement !== null) {
      block = block.parentElement;
    }

    const style = getComputedStyle(block);

    return block.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight);
  };

  for (const piece of textPieces(main)) {
    const cover = touchable.find((control) => covers(control, piece));
    const column = columnWidth(piece.element);
    const quote = `"${piece.words.join(' ').slice(0, 60)}"`;

    if (cover !== undefined) {
      const rightEdges = piece.lines.map((line) => line.right);
      const end = Math.max(...rightEdges);

      findings.push({
        rule: 'f-covered-text',
        measured: `${quote} ends at ${Math.round(end)}, ` +
          `the control starts at ${Math.round(cover.getBoundingClientRect().left)}`,
        part: describe(cover),
      });
    }

    if (piece.words.length > 1 && piece.lines.length > 1 && column < narrowText) {
      findings.push({
        rule: 'g-squeezed-text',
        measured: `${quote} has ${Math.round(column)} for ${piece.lines.length} lines, ${narrowText} at least`,
        part: describe(piece.element),
      });
    }
  }

  return findings;
}

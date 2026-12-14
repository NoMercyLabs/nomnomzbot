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

import { mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';

import { ensureWords, i18n } from '@/i18n';

import StepFields from '../components/StepFields.vue';
import type { FieldRow } from '../components/stepFields';
import { pipelineWords } from '../components/stepWords';

function row(name: string, group?: string, value?: number, placeholder?: string): FieldRow {
  return {
    name,
    label: name,
    kind: 'number',
    control: 'number',
    value,
    help: '',
    choices: [],
    required: false,
    templated: false,
    target: 'action',
    group,
    placeholder,
  };
}

const placed = (values: Partial<Record<'x' | 'y' | 'width' | 'height', number>> = {}): FieldRow[] => [
  row('x', 'placement', values.x, 'Centered'),
  row('y', 'placement', values.y, 'Centered'),
  row('width', 'placement', values.width, 'Widget default'),
  row('height', 'placement', values.height, 'Widget default'),
];

let view: VueWrapper;

// The stage lays out 960 x 540 on screen for a 1920 x 1080 stream, so one screen pixel is two stream pixels.
function stageSide(size: number) {
  return function side(this: HTMLElement): number {
    return this.hasAttribute('data-stage')
      ? size
      : 0;
  };
}

function open(rows: FieldRow[]): void {
  vi.spyOn(HTMLElement.prototype, 'offsetWidth', 'get').mockImplementation(stageSide(960));
  vi.spyOn(HTMLElement.prototype, 'offsetHeight', 'get').mockImplementation(stageSide(540));

  view = mount(StepFields, {
    props: { rows, keyPrefix: 'show_media' },
    attachTo: document.body,
    global: { plugins: [i18n] },
  });
}

function pointer(target: Element, type: string, clientX: number, clientY: number): void {
  target.dispatchEvent(new MouseEvent(type, {
    bubbles: true,
    clientX,
    clientY,
    button: 0,
  }));
}

async function drag(selector: string, byX: number, byY: number): Promise<void> {
  const target = view.get(selector).element;

  pointer(target, 'pointerdown', 100, 100);
  pointer(target, 'pointermove', 100 + byX, 100 + byY);
  pointer(target, 'pointerup', 100 + byX, 100 + byY);
  await view.vm.$nextTick();
}

/** Everything the form wrote, edit by edit. */
const written = (): unknown[] => (view.emitted('change') ?? []).map((args) => args[1]);

beforeAll(async () => {
  await ensureWords(pipelineWords);
});

afterEach(() => {
  view.unmount();
  vi.restoreAllMocks();
});

// Stoney, 2026-12-14: placing a picture by typing four numbers is placing it blind.
describe('the placement preview', () => {
  it('moves the centered box by dragging it, and writes the place once', async () => {
    open(placed());

    await drag('[data-stage-box]', 50, 20);

    // The default box is 480 x 270 in the middle (720, 405); the drag adds 100 and 40 stream pixels.
    expect(written()).toEqual([{ x: 820, y: 445 }]);
  });

  it('resizes from a corner and keeps the shape, with the opposite corner in place', async () => {
    open(placed({ x: 100, y: 100 }));

    await drag('[data-handle="se"]', 48, 27);

    expect(written()).toEqual([{
      x: 100,
      y: 100,
      width: 576,
      height: 324,
    }]);
  });

  // Away from every snap line, so only the click threshold decides.
  it('treats a press that travels under 3 screen pixels as a click and writes nothing', async () => {
    open(placed({ x: 100, y: 100 }));

    await drag('[data-stage-box]', 2, 0);

    expect(written()).toEqual([]);
  });

  it('moves the box once a press travels 3 screen pixels or more', async () => {
    open(placed({ x: 100, y: 100 }));

    await drag('[data-stage-box]', 4, 0);

    expect(written()).toEqual([{ x: 108, y: 100 }]);
  });

  it('keeps the box on the stream when it is dragged past an edge', async () => {
    open(placed({ x: 100, y: 100 }));

    await drag('[data-stage-box]', -500, -500);

    expect(written()).toEqual([{ x: 0, y: 0 }]);
  });

  it('moves with the arrow keys, ten at a time with Shift', async () => {
    open(placed({ x: 100, y: 100 }));

    await view.get('[data-stage-box]').trigger('keydown', { key: 'ArrowRight' });
    await view.get('[data-stage-box]').trigger('keydown', { key: 'ArrowDown', shiftKey: true });

    expect(written()).toEqual([
      { x: 101, y: 100 },
      { x: 100, y: 110 },
    ]);
  });

  it('empties all four numbers with Reset, so the box is centered at the widget size again', async () => {
    open(placed({
      x: 100,
      y: 100,
      width: 640,
      height: 360,
    }));

    await view.get('[data-placement-reset]').trigger('click');

    expect(written()).toEqual([{
      x: undefined,
      y: undefined,
      width: undefined,
      height: undefined,
    }]);
  });

  // Stoney 2026-12-14: "the cursor needs to change to resize when on a resize handler".
  it('shows the resize cursor of each corner and edge', () => {
    open(placed());

    const cursors = view
      .findAll<HTMLElement>('[data-handle]')
      .map((handle) => [handle.attributes('data-handle'), handle.element.style.cursor]);

    expect(Object.fromEntries(cursors)).toEqual({
      nw: 'nwse-resize',
      n: 'ns-resize',
      ne: 'nesw-resize',
      e: 'ew-resize',
      se: 'nwse-resize',
      s: 'ns-resize',
      sw: 'nesw-resize',
      w: 'ew-resize',
    });
  });

  it('shows the four numbers under the box, each saying what empty means', () => {
    open(placed());

    const inputs = view.findAll('[data-placement] input');

    expect(inputs.map((input) => input.attributes('placeholder'))).toEqual([
      'Centered',
      'Centered',
      'Widget default',
      'Widget default',
    ]);
  });
});

describe('the folded options', () => {
  it('keeps the rarely touched fields closed until asked for', async () => {
    open([row('urls'), row('volume', 'more', undefined, '0, silent')]);

    expect(view.find('[data-step-field="urls"]').exists()).toBe(true);
    expect(view.find('[data-step-field="volume"]').exists()).toBe(false);

    await view.get('[data-more-trigger]').trigger('click');

    expect(view.find('[data-step-field="volume"]').exists()).toBe(true);
    expect(view.get('[data-step-field="volume"] input').attributes('placeholder')).toBe('0, silent');
  });
});

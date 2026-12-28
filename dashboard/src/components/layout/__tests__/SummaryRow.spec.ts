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
import { describe, expect, it } from 'vitest';

import SummaryRow from '@/components/layout/SummaryRow.vue';

const startGhost = '[&>[data-variant=ghost][data-size^=icon]:first-child]:-ml-2';
const endGhost = '[&>[data-variant=ghost][data-size^=icon]:last-child]:-mr-2';

function mountRow(slots: Record<string, string> = {}): VueWrapper {
  return mount(SummaryRow, {
    props: { title: 'Twitch' },
    slots,
  });
}

function pill(wrapper: VueWrapper): string {
  return wrapper.find('[data-slot="summary-row-body"]').classes().join(' ');
}

describe('summary row truncation', () => {
  it('wraps a long title by default', () => {
    const wrapper = mount(SummaryRow, { props: { title: 'Spaghetti Code' } });

    expect(wrapper.find('[data-slot="summary-row-title"]').classes()).not.toContain('truncate');
  });

  it('keeps a minimum text width and cuts the title with an ellipsis when truncate is set', () => {
    const wrapper = mount(SummaryRow, { props: { title: 'Spaghetti Code', truncate: true } });
    const text = wrapper.find('[data-slot="summary-row-text"]');

    expect(wrapper.find('[data-slot="summary-row-title"]').classes()).toContain('truncate');
    expect(text.classes()).toContain('min-w-24');
  });
});

describe('summary row chevron', () => {
  it('ends a row that opens something with a chevron, and no other row', () => {
    const opening = mount(SummaryRow, { props: {
      title: 'Voice',
      pick: true,
      chevron: true,
    } });
    const plain = mount(SummaryRow, { props: { title: 'Voice', pick: true } });

    expect(opening.find('[data-slot="summary-row-chevron"]').exists()).toBe(true);
    expect(opening.find('[data-slot="summary-row-body"]').element.tagName).toBe('BUTTON');
    expect(plain.find('[data-slot="summary-row-chevron"]').exists()).toBe(false);
  });
});

describe('summary row visual balance', () => {
  it('gives text with no icon and no button the same 12px inset on both sides', () => {
    const wrapper = mountRow();

    expect(pill(wrapper)).toContain('px-(--row-pad-x)');
    expect(wrapper.find('[data-slot="summary-row-trailing"]').exists()).toBe(false);
  });

  it('keeps the start icon inside the 12px inset', () => {
    const wrapper = mountRow({ leading: '<svg data-test="icon" />' });
    const body = wrapper.find('[data-slot="summary-row-body"]');

    expect(pill(wrapper)).toContain('px-(--row-pad-x)');
    expect(body.element.firstElementChild?.getAttribute('data-test')).toBe('icon');
  });

  it('keeps the end icon inside the 12px inset', () => {
    const wrapper = mountRow({ end: '<svg data-test="icon" />' });
    const body = wrapper.find('[data-slot="summary-row-body"]');

    expect(pill(wrapper)).toContain('px-(--row-pad-x)');
    expect(body.element.lastElementChild?.getAttribute('data-test')).toBe('icon');
  });

  it('pulls a ghost start button left by its own padding so its ink meets the inset', () => {
    const wrapper = mountRow({ leading: '<button data-variant="ghost">Go</button>' });

    expect(pill(wrapper)).toContain(startGhost);
  });

  it('pulls a ghost end button right by its own padding so its ink meets the inset', () => {
    const wrapper = mountRow({ end: '<button data-variant="ghost">Go</button>' });

    expect(pill(wrapper)).toContain(endGhost);
  });

  it('gives a trailing button outside the body the 12px right inset, less its ghost padding', () => {
    const wrapper = mountRow({ trailing: '<button data-variant="ghost">Go</button>' });
    const trailing = wrapper.find('[data-slot="summary-row-trailing"]');

    expect(trailing.classes()).toContain('pr-(--row-pad-x)');
    expect(trailing.classes()).toContain(endGhost);
  });

  it('moves only an icon button into the inset: a text button has an edge that lines up itself', () => {
    const wrapper = mountRow({ trailing: '<button data-variant="ghost">Go</button>' });
    const classes = wrapper.find('[data-slot="summary-row-trailing"]').classes();
    const pulled = classes.filter((name) => name.includes('-mr-'));

    expect(pulled).toEqual([endGhost]);
  });

  it('spaces two trailing buttons apart and pulls in only the last ghost one', () => {
    const wrapper = mountRow({
      trailing:
        '<button data-variant="ghost">Poll</button><button data-variant="ghost">Prediction</button>',
    });
    const classes = wrapper.find('[data-slot="summary-row-trailing"]').classes();

    expect(classes).toContain('gap-2');

    expect(
      classes
        .filter((name) => name.includes('-mr-'))
        .every((name) => name.includes(':last-child]')),
    ).toBe(true);
  });
});

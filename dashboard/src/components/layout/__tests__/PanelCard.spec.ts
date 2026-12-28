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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, nextTick, ref } from 'vue';

import { failed } from '@/api/errors';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import { i18n } from '@/i18n';

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

function panel(state: PanelState, extra: Record<string, unknown> = {}): VueWrapper {
  return mount(PanelCard, {
    props: {
      title: 'Chat',
      state,
      ...extra,
    },
    slots: { default: '<p>the rows</p>' },
    global: { plugins: [i18n] },
  });
}

// WP-UI-105: a panel said only "could not load" while the server had answered why.
describe('the reason of a failed panel', () => {
  it('shows what the server answered, and keeps the text of a bot fault away', () => {
    const refusal = failed('quotes', 403, { detail: 'Quotes need the editor role.' });
    const fault = failed('quotes', 500, { detail: 'NullReferenceException' });
    const refusedPanel = panel('error', { errorText: 'No quotes.', error: refusal });
    const brokenPanel = panel('error', { errorText: 'No quotes.', error: fault });

    expect(refusedPanel.find('[role="alert"]').text()).toContain('Quotes need the editor role.');
    expect(brokenPanel.find('[role="alert"]').text()).toContain('No quotes.');
    expect(brokenPanel.find('[role="alert"]').text()).not.toContain('NullReferenceException');
  });

  it('says another cause for a 403 than for a 500', () => {
    const cause = (status: number): string =>
      panel('error', { error: failed('quotes', status) }).get('[data-slot="panel-error-reason"]').text();

    expect(cause(403)).toBe('You do not have the right for this. Ask the owner of the channel for access.');
    expect(cause(500)).toBe('The bot had a problem. Try again in a moment.');
  });

  it('copies the ID the server logged, and shows no ID when the server sent none', async () => {
    const writeText = vi.fn<(text: string) => Promise<void>>(async () => undefined);

    vi.stubGlobal('navigator', { clipboard: { writeText } });

    const logged = panel('error', { error: failed('quotes', 500, { requestId: '3f9a1c07' }) });
    const unlogged = panel('error', { error: failed('quotes', 500) });

    await logged.get('[data-copy-link]').trigger('click');
    vi.unstubAllGlobals();

    expect(logged.get('[data-slot="error-id"]').text()).toContain('3f9a1c07');
    expect(writeText).toHaveBeenCalledWith('3f9a1c07');
    expect(unlogged.find('[data-slot="error-id"]').exists()).toBe(false);
  });
});

// Review 2026-11-14 (D18): a panel whose body is only results drew a divider over an empty body until one came.
describe('the panel card body', () => {
  it('draws no body and no head divider while every slot line is hidden, and both once one shows', async () => {
    const shown = ref(false);
    const Host = defineComponent({
      components: { PanelCard },
      setup: () => ({ shown }),
      template: '<PanelCard title="History"><p v-if="shown" data-result>done</p></PanelCard>',
    });
    const wrapper = mount(Host, { global: { plugins: [i18n] } });

    expect(wrapper.find('header').classes()).not.toContain('border-b');
    expect(wrapper.findAll('section > div')).toHaveLength(0);

    shown.value = true;
    await nextTick();

    expect(wrapper.find('header').classes()).toContain('border-b');
    expect(wrapper.find('section > div [data-result]').exists()).toBe(true);
  });
});

// Stoney 2026-10-14: the description wrapped word by word beside the header tabs ("stop making me nitpick").
describe('the panel card header', () => {
  it('keeps the actions on the title row and gives the description the full width below', () => {
    const wrapper = mount(PanelCard, {
      props: {
        title: 'This session',
        description: '0 test runs since you opened this page',
      },
      slots: { actions: '<div data-tabs>All Failed Tests</div>' },
      global: { plugins: [i18n] },
    });
    const header = wrapper.find('header');
    const actions = wrapper.find('[data-slot="panel-actions"]');
    const description = header.find('p');

    // The title keeps its whole width; when the actions do not fit beside it they move to their own row
    // (owner 2026-10-14: "this session is wrapped when we have more than enough room").
    expect(header.classes()).toEqual(expect.arrayContaining(['flex', 'flex-wrap']));
    expect(header.find('h2').classes()).toEqual(expect.arrayContaining(['flex-[1_0_auto]', 'max-w-full']));
    expect(actions.find('[data-tabs]').exists()).toBe(true);
    // The growing title pushes the actions right; wrapped, they start at the left edge with the title and the
    // description, never right-aligned under them (owner 2026-10-14: "you created a staircase again").
    expect(actions.classes()).not.toContain('ml-auto');
    expect(description.classes()).toContain('basis-full');
  });

  it('renders its title as an h2 unless the page makes the card its h1', () => {
    const section = panel('ready');
    const task = panel('ready', { heading: 'h1' });

    expect(section.find('h2').text()).toBe('Chat');
    expect(section.find('h1').exists()).toBe(false);
    expect(task.find('h1').text()).toBe('Chat');
    expect(task.find('h2').exists()).toBe(false);
    expect(task.find('h1').classes()).toContain('font-semibold');
  });

  // Mobile ledger MU-01: the Add button and the Playback switch cannot fit one 390 px row, so the actions wrap.
  it('lets several actions wrap onto a second line instead of overflowing', () => {
    const wrapper = mount(PanelCard, {
      props: { title: 'Now playing' },
      slots: { actions: '<button>Add button</button><label>Playback</label>' },
      global: { plugins: [i18n] },
    });

    expect(wrapper.find('[data-slot="panel-actions"]').classes()).toContain('flex-wrap');
  });

  // Owner 2026-11-19: the Save of a long settings panel scrolled out of view. The footer sticks to the bottom of
  // the page's scroll area, on an opaque card ground, and the card clips without becoming a scroll box itself
  // (overflow-hidden would stop the footer from sticking).
  it('keeps its footer stuck to the bottom of the scroll area while the card scrolls past', () => {
    const wrapper = mount(PanelCard, {
      props: { title: 'Settings' },
      slots: { default: '<p>rows</p>', footer: '<button>Save</button>' },
      global: { plugins: [i18n] },
    });

    expect(wrapper.find('footer').classes()).toEqual(expect.arrayContaining(['sticky', 'bottom-0', 'bg-card']));
    expect(wrapper.find('[data-slot="panel-card"]').classes()).toContain('overflow-clip');
    expect(wrapper.find('[data-slot="panel-card"]').classes()).not.toContain('overflow-hidden');
  });

  // On a phone the stuck "Show older messages" lay behind the bottom bar, and a tap on it opened the Stream page.
  it('stands its footer after the last row when it shows more rows, only says something, or is on a phone', () => {
    const wrapper = mount(PanelCard, {
      props: { title: 'Spoken history' },
      slots: { default: '<p>rows</p>', footer: '<button data-slot="show-more">Show older messages</button>' },
      global: { plugins: [i18n] },
    });

    expect(wrapper.find('footer').classes()).toEqual(expect.arrayContaining([
      'has-data-[slot=show-more]:static',
      'not-has-[button,a,input,textarea]:static',
      'max-md:in-data-[slot=frame]:static',
    ]));
  });
});

describe('the panel card states', () => {
  it('shows its rows only when ready', () => {
    expect(panel('ready').text()).toContain('the rows');
    expect(panel('empty').text()).not.toContain('the rows');
    expect(panel('error').text()).not.toContain('the rows');
    expect(panel('loading').text()).not.toContain('the rows');
  });

  it('keeps the skeleton invisible in its place for 300 ms and shows it after', async () => {
    const wrapper = panel('loading');

    vi.advanceTimersByTime(299);
    await wrapper.vm.$nextTick();
    expect(wrapper.get('[data-slot="skeleton"]').classes()).toContain('invisible');

    vi.advanceTimersByTime(1);
    await wrapper.vm.$nextTick();
    expect(wrapper.get('[data-slot="skeleton"]').classes()).not.toContain('invisible');
  });

  it('draws the shape and the number of what it loads', () => {
    const shapeOf = (extra: Record<string, unknown>) => {
      const loading = panel('loading', extra).get('[data-slot="panel-loading"]');

      return [
        loading.get('[data-shape]').attributes('data-shape'),
        loading.findAll('[data-slot="skeleton"]').length,
      ];
    };

    expect(shapeOf({ skeleton: 'list', skeletonCount: 6 })).toEqual(['list', 6]);
    expect(shapeOf({ skeleton: 'tiles', skeletonCount: 4 })).toEqual(['tiles', 4]);
    // The takeaway line and the drawing.
    expect(shapeOf({ skeleton: 'chart' })).toEqual(['chart', 2]);
  });

  it('keeps its rows while they refresh, and dims them only when that takes long', async () => {
    const wrapper = panel('ready', { refreshing: true });
    const body = wrapper.get('[data-slot="panel-body"]');

    vi.advanceTimersByTime(299);
    await wrapper.vm.$nextTick();
    expect(body.attributes('aria-busy')).toBeUndefined();

    vi.advanceTimersByTime(1);
    await wrapper.vm.$nextTick();
    expect(body.attributes('aria-busy')).toBe('true');
    expect(body.text()).toContain('the rows');

    await wrapper.setProps({ refreshing: false });
    expect(body.attributes('aria-busy')).toBeUndefined();
  });

  it('never shows a skeleton when the data arrives in 100 ms', async () => {
    const wrapper = panel('loading');

    vi.advanceTimersByTime(100);
    await wrapper.vm.$nextTick();
    expect(wrapper.get('[data-slot="skeleton"]').classes()).toContain('invisible');
    await wrapper.setProps({ state: 'ready' });
    vi.advanceTimersByTime(500);
    await wrapper.vm.$nextTick();

    expect(wrapper.find('[data-slot="skeleton"]').exists()).toBe(false);
    expect(wrapper.text()).toContain('the rows');
  });

  it('puts the empty slot inside the empty state, with its action', () => {
    const wrapper = mount(PanelCard, {
      props: {
        title: 'Chat',
        state: 'empty',
      },
      slots: {
        empty: '<div data-slot="panel-empty" data-empty-kind="none"><button data-make>Make one</button></div>',
      },
      global: { plugins: [i18n] },
    });

    expect(wrapper.findAll('[data-slot="panel-empty"]')).toHaveLength(1);
    expect(wrapper.find('[data-slot="panel-empty"] button[data-make]').text()).toBe('Make one');
  });

  it('renders the empty text through the empty state with its kind', () => {
    const empty = panel('empty', { emptyText: 'No commands yet.' }).find('[data-slot="panel-empty"]');

    expect(empty.attributes('data-empty-kind')).toBe('none');
    expect(empty.text()).toBe('No commands yet.');
  });

  it('passes the empty kind on, so a search or a filter shows its own empty state', () => {
    const kinds = ['noMatch', 'filtered', 'gated'] as const;

    for (const emptyKind of kinds) {
      const empty = panel('empty', { emptyKind }).find('[data-slot="panel-empty"]');

      expect(empty.attributes('data-empty-kind')).toBe(emptyKind);
    }
  });

  it('shows the empty text it is given, else the shared words', () => {
    expect(panel('empty', { emptyText: 'No commands yet.' }).text()).toContain('No commands yet.');
    expect(panel('empty').text()).toContain('Nothing here yet.');
  });

  it('shows the error with a retry that emits retry', async () => {
    const wrapper = panel('error');

    expect(wrapper.find('[role="alert"]').text()).toContain('This panel could not load.');
    await wrapper.find('button').trigger('click');

    expect(wrapper.emitted('retry')).toHaveLength(1);
  });

  it('keeps the same head and body frame in every state', () => {
    const states: PanelState[] = ['ready', 'loading', 'empty', 'error'];

    states.forEach((state) => {
      const wrapper = panel(state);

      expect(wrapper.find('h2').text()).toBe('Chat');
      expect(wrapper.find('.flex-1.overflow-y-auto').exists()).toBe(true);
    });
  });
});

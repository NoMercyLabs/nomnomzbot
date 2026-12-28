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

import { enableAutoUnmount, mount } from '@vue/test-utils';
import { afterEach, describe, expect, it } from 'vitest';
import { defineComponent, h } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import DetailClose from '@/components/layout/DetailClose.vue';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import { useQueryPane } from '@/composables/useQueryPane';

const props = {
  idleTitle: 'Pick a timer',
  idleText: 'Choose a timer to edit it.',
  missingText: 'That timer is gone.',
  backLabel: 'Back to timers',
};
const editor = '<div data-editor>Editor</div>';
const router = createRouter({
  history: createMemoryHistory(),
  routes: [{ path: '/:page(.*)*', component: { template: '<div />' } }],
});
const global = { plugins: [router], mocks: { $t: (key: string): string => key } };

const mountOpen = () =>
  mount(DetailEditorPane, {
    props: {
      ...props,
      open: true,
    },
    slots: { default: () => h(DetailClose) },
    global,
  });

function pressEscape(from: EventTarget = document.body): void {
  from.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
}

enableAutoUnmount(afterEach);

describe('the detail editor pane', () => {
  it('shows the idle title and text, and no editor or Back link, when nothing is open', () => {
    const wrapper = mount(DetailEditorPane, {
      props: {
        ...props,
        open: false,
      },
      slots: { default: editor },
      global,
    });
    const empty = wrapper.find('[data-slot="panel-empty"]');

    expect(wrapper.text()).toContain('Pick a timer');
    expect(empty.attributes('data-empty-kind')).toBe('none');
    expect(empty.text()).toContain('Choose a timer to edit it.');
    expect(wrapper.find('[data-editor]').exists()).toBe(false);
    expect(wrapper.find('[data-detail-back]').exists()).toBe(false);
  });

  it('shows the missing text, with the Back link, when the open row is gone', () => {
    const wrapper = mount(DetailEditorPane, {
      props: {
        ...props,
        open: true,
        missing: true,
      },
      slots: { default: editor },
      global,
    });
    const empty = wrapper.find('[data-slot="panel-empty"]');

    expect(empty.attributes('data-empty-kind')).toBe('noMatch');
    expect(empty.text()).toContain('That timer is gone.');
    expect(wrapper.find('[data-editor]').exists()).toBe(false);
    expect(wrapper.find('[data-detail-back]').exists()).toBe(true);
  });

  it('shows the editor and a phone-only Back link that emits back', async () => {
    const wrapper = mount(DetailEditorPane, {
      props: {
        ...props,
        open: true,
      },
      slots: { default: editor },
      global,
    });
    const back = wrapper.find('[data-detail-back]');

    expect(wrapper.find('[data-editor]').exists()).toBe(true);
    expect(wrapper.find('[data-slot="panel-empty"]').exists()).toBe(false);
    expect(back.text()).toContain('Back to timers');
    expect(back.classes()).toContain('md:hidden');

    await back.trigger('click');

    expect(wrapper.emitted('back')).toHaveLength(1);
  });

  // The back link once was a button, so it could not open in a new tab. A click for a new tab must also leave the
  // typed work in this one alone.
  it('links Back to the list address, and a click for a new tab leaves the pane open', async () => {
    await router.push('/timers?timer=t1&sort=name');

    const page = mount(defineComponent({
      setup() {
        useQueryPane('timer');

        return () => h(DetailEditorPane, { ...props, open: true });
      },
    }), { global });
    const pane = page.getComponent(DetailEditorPane);
    const back = page.get('a[data-detail-back]');

    expect(back.attributes('href')).toBe('/timers?sort=name');

    await back.trigger('click', { ctrlKey: true });
    expect(pane.emitted('back')).toBeUndefined();

    await back.trigger('click');
    expect(pane.emitted('back')).toHaveLength(1);
    expect(router.currentRoute.value.query.timer).toBe('t1');
  });

  it('gives the editor a cross that closes the pane', async () => {
    const wrapper = mountOpen();

    await wrapper.get('[data-detail-close]').trigger('click');

    expect(wrapper.emitted('back')).toHaveLength(1);
  });

  it('closes on Escape, but only while a row is open', async () => {
    const wrapper = mountOpen();

    pressEscape();
    expect(wrapper.emitted('back')).toHaveLength(1);

    await wrapper.setProps({ open: false });
    pressEscape();
    expect(wrapper.emitted('back')).toHaveLength(1);
  });

  it.each([
    ['a field', '<input>', 'input'],
    ['an open menu', '<div role="menu" data-state="open"></div>', null],
    ['an open dialog', '<div data-dismissable-layer data-state="open"></div>', null],
    // The focus is outside the code editor, yet the Escape is for that window: closing the page loses the code.
    ['an open code editor', '<div data-own-keys></div>', null],
  ])('leaves the pane open when the Escape is for %s', (_name, html, from) => {
    const wrapper = mountOpen();
    const other = document.createElement('div');

    other.innerHTML = html;
    document.body.append(other);

    pressEscape(from === null
      ? document.body
      : other.querySelector(from)!);

    other.remove();

    expect(wrapper.emitted('back')).toBeUndefined();
  });
});

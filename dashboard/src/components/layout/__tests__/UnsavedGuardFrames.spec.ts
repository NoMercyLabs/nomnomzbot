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

import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, ref } from 'vue';
import { createMemoryHistory, createRouter, RouterView, useRouter, type Router } from 'vue-router';

import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import ListDetail from '@/components/layout/ListDetail.vue';
import SettingsPageFrame from '@/views/dashboard/settings/components/SettingsPageFrame.vue';
import { useUnsavedGuard } from '@/composables/useUnsavedGuard';
import { i18n } from '@/i18n';

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

const saved = vi.fn<(text: string) => void>();

// An editor like the quote editor: a text it can save, and what it sent last.
const TypingEditor = defineComponent({
  setup() {
    const text = ref<string>('');

    useUnsavedGuard({
      dirty: () => text.value !== '',
      save: () => {
        saved(text.value);
        text.value = '';

        return Promise.resolve(true);
      },
      discard: () => {
        text.value = '';
      },
    });

    return () =>
      h('textarea', {
        'data-typed': '',
        value: text.value,
        onInput: (event: Event) => {
          text.value = (event.target as HTMLTextAreaElement).value;
        },
      });
  },
});

function type(value: string): void {
  const field = document.body.querySelector<HTMLTextAreaElement>('[data-typed]')!;

  field.value = value;
  field.dispatchEvent(new Event('input', { bubbles: true }));
}

const typed = (): string => document.body.querySelector<HTMLTextAreaElement>('[data-typed]')!.value;
const ask = (): Element | null => document.body.querySelector('[data-unsaved-ask]');

async function answer(choice: 'save' | 'discard' | 'stay'): Promise<void> {
  document.body.querySelector<HTMLButtonElement>(`[data-unsaved-${choice}]`)!.click();
  await flushPromises();
}

async function pageAt(path: string, page: ReturnType<typeof defineComponent>): Promise<Router> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/a', component: page },
      { path: '/b', component: { render: () => h('div') } },
    ],
  });

  await router.push(path);

  mounted = mount({ render: () => h(RouterView) }, {
    attachTo: document.body,
    global: { plugins: [router, i18n] },
  });

  await flushPromises();

  return router;
}

describe('a list with a detail that holds typed work', () => {
  const rows = defineComponent({
    setup() {
      const router = useRouter();

      return () =>
        h(ListDetail, { showDetail: true }, {
          list: () => h('button', {
            'data-row': '2',
            onClick: () => router.replace({ query: { row: '2' } }),
          }),
          detail: () => h(DetailEditorPane, {
            open: true,
            idleTitle: 'Pick',
            idleText: 'Pick one',
            backLabel: 'Back',
            onBack: () => router.replace({ query: {} }),
          }, { default: () => h(TypingEditor) }),
        });
    },
  });

  const open = (): Promise<Router> => pageAt('/a', rows);

  it('asks before another row replaces the typed text, and Stay keeps the text', async () => {
    const router = await open();

    type('a new quote');
    document.body.querySelector<HTMLButtonElement>('[data-row]')!.click();
    await flushPromises();

    expect(ask()).not.toBeNull();
    expect(router.currentRoute.value.query.row).toBeUndefined();

    await answer('stay');

    expect(ask()).toBeNull();
    expect(typed()).toBe('a new quote');
    expect(router.currentRoute.value.query.row).toBeUndefined();
  });

  it('moves to the other row after Discard, and after Save it sends the text first', async () => {
    const router = await open();

    type('thrown away');
    document.body.querySelector<HTMLButtonElement>('[data-row]')!.click();
    await flushPromises();
    await answer('discard');

    expect(router.currentRoute.value.query.row).toBe('2');
    expect(saved).not.toHaveBeenCalled();

    await router.replace({ query: {} });
    type('kept');
    document.body.querySelector<HTMLButtonElement>('[data-row]')!.click();
    await flushPromises();
    await answer('save');

    expect(saved).toHaveBeenCalledWith('kept');
    expect(router.currentRoute.value.query.row).toBe('2');
  });

  it('asks on Escape, and does not close until Discard', async () => {
    const router = await open();

    await router.replace({ query: { row: '2' } });
    type('half typed');
    document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await flushPromises();

    expect(ask()).not.toBeNull();
    expect(router.currentRoute.value.query.row).toBe('2');

    await answer('stay');

    expect(typed()).toBe('half typed');
    expect(router.currentRoute.value.query.row).toBe('2');

    document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await flushPromises();
    await answer('discard');

    expect(router.currentRoute.value.query.row).toBeUndefined();
  });
});

describe('a settings page that holds typed work', () => {
  it('asks before the route changes, and Stay keeps the route and the text', async () => {
    const page = defineComponent({
      render: () => h(SettingsPageFrame, { title: 'Quotes' }, { default: () => h(TypingEditor) }),
    });
    const router = await pageAt('/a', page);

    type('unsent');
    const leaving = router.push('/b');

    await flushPromises();

    expect(ask()).not.toBeNull();

    await answer('stay');
    await leaving;

    expect(router.currentRoute.value.path).toBe('/a');
    expect(typed()).toBe('unsent');
  });

  it('changes the route without asking when nothing is typed', async () => {
    const page = defineComponent({
      render: () => h(SettingsPageFrame, { title: 'Quotes' }, { default: () => h(TypingEditor) }),
    });
    const router = await pageAt('/a', page);

    await router.push('/b');

    expect(router.currentRoute.value.path).toBe('/b');
    expect(ask()).toBeNull();
  });
});

describe('a form dialog that holds typed work', () => {
  function dialog(open: boolean) {
    const closed = vi.fn<(open: boolean) => void>();

    mounted = mount(FormDialog, {
      props: {
        open,
        title: 'New quote',
        action: 'Add',
        'onUpdate:open': closed,
      },
      slots: { default: () => h('input', { 'data-typed': '' }) },
      attachTo: document.body,
      global: { plugins: [i18n] },
    });

    return closed;
  }

  function press(key: string): void {
    document.body
      .querySelector('[role="dialog"]')!
      .dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true }));
  }

  it('closes on Escape without asking while nothing is typed', async () => {
    const closed = dialog(true);

    await flushPromises();
    press('Escape');
    await flushPromises();

    expect(closed).toHaveBeenCalledWith(false);
    expect(ask()).toBeNull();
  });

  it('asks on Escape and on Cancel once text is typed, and Stay keeps the text', async () => {
    const closed = dialog(true);

    await flushPromises();
    type('half');
    press('Escape');
    await flushPromises();

    expect(ask()).not.toBeNull();
    expect(closed).not.toHaveBeenCalled();

    await answer('stay');

    expect(typed()).toBe('half');

    document.body.querySelector<HTMLButtonElement>('[data-form-cancel]')!.click();
    await flushPromises();

    expect(ask()).not.toBeNull();

    await answer('discard');

    expect(closed).toHaveBeenCalledWith(false);
  });

  it('Save in the ask sends the form and leaves the dialog for its owner to close', async () => {
    const closed = dialog(true);
    const submitted = vi.fn<() => void>();

    mounted?.setProps({ onSubmit: submitted });
    await flushPromises();
    type('typed');
    press('Escape');
    await flushPromises();
    await answer('save');

    expect(submitted).toHaveBeenCalledOnce();
    expect(closed).not.toHaveBeenCalled();
  });
});

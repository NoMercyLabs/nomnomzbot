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

import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, provide, ref, shallowRef, watchEffect } from 'vue';

import { i18n } from '@/i18n';

import CodeEditorWindow from '../CodeEditorWindow.vue';
import { editorHostKey, type CloseGuard } from '../editorHost';

const held = vi.hoisted(() => ({ files: {} as Record<string, string> }));

vi.mock('@/composables/useCurrentChannel', async () => {
  const { ref: channelRef } = await import('vue');

  return { useCurrentChannel: () => ({ channelId: channelRef('c1') }) };
});

// Monaco does not run in jsdom: the workspace is a stand-in that answers with the files the test holds.
vi.mock('../CodeEditorWorkspace.vue', async () => {
  const { defineComponent: define, h: render } = await import('vue');

  return {
    default: define({
      name: 'CodeEditorWorkspace',
      props: ['files', 'entry', 'language'],
      emits: ['save', 'edit', 'fireEvent', 'closeEvent'],
      setup(_props, { expose, slots }) {
        expose({
          snapshot: () => held.files,
          replaceFiles: () => undefined,
          showConsole: () => undefined,
          fixAll: async () => undefined,
          reveal: async () => undefined,
        });

        return () => render('div', { 'data-workspace': '' }, slots.aside?.());
      },
    }),
  };
});

vi.mock('../preview/WidgetPreviewPane.vue', async () => {
  const { defineComponent: define, h: render } = await import('vue');

  return {
    default: define({
      name: 'WidgetPreviewPane',
      props: ['widget', 'entry'],
      setup(props, { expose }) {
        expose({
          schedule: () => undefined,
          applySettings: () => undefined,
          fire: () => undefined,
          refresh: () => undefined,
        });

        return () => render('div', { 'data-widget-preview': props.widget?.id });
      },
    }),
  };
});

const opened = { 'src/App.vue': '<template><p>hi</p></template>' };
const widget = {
  id: 'w1',
  name: 'Feather Alert',
  settings: {},
};

let mounted: VueWrapper | null = null;
// The guard the window registered with its host; null before it mounts and after it leaves.
let guard: CloseGuard | null = null;

function host(embedded: boolean) {
  return defineComponent({
    setup() {
      const controls = ref<HTMLElement | null>(null);
      const guardRef = shallowRef<CloseGuard | null>(null);

      if (embedded) {
        provide(editorHostKey, { controls, guard: guardRef });
      }

      watchEffect(() => {
        guard = guardRef.value;
      });

      return () => [
        h('div', { 'data-host-controls': '', ref: controls }),
        h(CodeEditorWindow, {
          title: 'Feather Alert',
          files: opened,
          entry: 'src/App.vue',
          language: 'vue',
          widget,
          save: async () => ({ ok: true, message: 'Saved' }),
        }),
      ];
    },
  });
}

function show(embedded: boolean): VueWrapper {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(host(embedded), {
    attachTo: document.body,
    global: { plugins: [createPinia(), i18n, [VueQueryPlugin, { queryClient }]] },
  });

  return mounted;
}

beforeEach(() => {
  held.files = { ...opened };
  guard = null;
  localStorage.clear();
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

describe('the code editor window inside another page', () => {
  it('has no frame, header or Close of its own, and fills the room it is given', async () => {
    const view = show(true);

    await flushPromises();

    const root = view.get('[data-code-editor-window]');

    expect(root.classes()).not.toContain('fixed');
    expect(root.attributes('role')).toBeUndefined();
    expect(view.find('header').exists()).toBe(false);
    expect(view.find('[data-editor-close]').exists()).toBe(false);
  });

  it('puts Save & Compile into the host bar', async () => {
    const view = show(true);

    await flushPromises();

    const bar = view.get('[data-host-controls]');

    expect(bar.find('[data-editor-save]').exists()).toBe(true);
    expect(bar.text()).toContain('Save & Compile');
  });

  it('shows the preview in the workspace side slot for its widget', async () => {
    const view = show(true);

    await flushPromises();

    expect(view.get('[data-widget-preview]').attributes('data-widget-preview')).toBe('w1');
  });
});

describe('leaving with unsaved code', () => {
  it('lets the host leave at once when nothing is edited', async () => {
    show(true);
    await flushPromises();

    const proceed = vi.fn<() => void>();

    guard?.(proceed);

    expect(proceed).toHaveBeenCalledOnce();
    expect(document.body.textContent).not.toContain('Unsaved changes');
  });

  it('asks first when code is edited, and leaves only when the edits are discarded', async () => {
    show(true);
    await flushPromises();

    held.files = { 'src/App.vue': '<template><p>changed</p></template>' };

    const proceed = vi.fn<() => void>();

    guard?.(proceed);
    await flushPromises();

    expect(proceed).not.toHaveBeenCalled();
    expect(document.body.textContent).toContain('Unsaved changes');

    const discard = Array.from(document.body.querySelectorAll('button'))
      .find((button) => button.textContent?.includes('Discard changes'));

    discard?.click();
    await flushPromises();

    expect(proceed).toHaveBeenCalledOnce();
  });

  it('stays when the viewer keeps editing', async () => {
    show(true);
    await flushPromises();

    held.files = { 'src/App.vue': '<template><p>changed</p></template>' };

    const proceed = vi.fn<() => void>();

    guard?.(proceed);
    await flushPromises();

    const keep = Array.from(document.body.querySelectorAll('button'))
      .find((button) => button.textContent?.includes('Keep editing'));

    keep?.click();
    await flushPromises();

    expect(proceed).not.toHaveBeenCalled();
  });
});

describe('the code editor window on the overlays page', () => {
  it('keeps its full-screen frame, its header and its own Close', async () => {
    const view = show(false);

    await flushPromises();

    expect(view.get('[data-code-editor-window]').classes()).toContain('fixed');
    expect(view.find('header [data-editor-close]').exists()).toBe(true);
    expect(view.find('header [data-editor-save]').exists()).toBe(true);
  });
});

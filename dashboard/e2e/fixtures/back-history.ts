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

// Test-only page for e2e/back-history.spec.ts: a detail with an Edit code link (the editor is part of the address)
// and a Test button (an inline flow), on the real router, the real history and the real back-step watcher.
// `?guard=20` adds a route guard that takes 20 ms, as the dashboard's own guards can; `?work=150` is how long the
// Test action runs.
import '@/styles/main.css';
import { createApp, defineComponent, h, ref } from 'vue';
import { createRouter, createWebHistory, RouterLink } from 'vue-router';

import { useEditorLink } from '@/components/code-editor/useEditorLink';
import InlineFlow from '@/components/layout/InlineFlow.vue';
import { useBackCloses, useBackLayer } from '@/composables/useBackCloses';
import { i18n } from '@/i18n';

const asked = new URLSearchParams(location.search);
const guardMs = Number(asked.get('guard') ?? 0);
const workMs = Number(asked.get('work') ?? 150);

function wait(ms: number): Promise<void> {
  return new Promise((resolve) => {
    setTimeout(resolve, ms);
  });
}

const router = createRouter({
  history: createWebHistory(),
  routes: [{ path: '/:any(.*)*', component: { render: () => null } }],
});

if (guardMs > 0) {
  router.beforeEach(() => wait(guardMs));
}

const Editor = defineComponent({
  emits: ['close'],
  setup(_, { emit }) {
    const close = (): void => {
      emit('close');
    };

    useBackLayer(ref(true), close);

    return () =>
      h('div', { 'data-editor': '' }, [
        h('button', {
          type: 'button',
          'data-editor-close': '',
          onClick: close,
        }, 'Close'),
      ]);
  },
});

const Detail = defineComponent({
  setup() {
    const open = ref(false);

    const editorLink = useEditorLink({
      ready: () => true,
      open: async () => {
        await wait(30);
        open.value = true;
      },
      isOpen: () => open.value,
      close: async () => {
        open.value = false;
        await wait(30);
      },
    });

    return () =>
      h('div', { 'data-detail': '' }, [
        h(RouterLink, {
          to: editorLink.to.value,
          replace: true,
          'data-edit-code': '',
        }, () => 'Edit code'),
        h(InlineFlow, {
          kind: 'run',
          label: 'Test',
          result: 'Sent',
          action: () => wait(workMs),
        }, () =>
          h('button', { type: 'button', 'data-test': '' }, 'Test')),
        open.value
          ? h(Editor, { onClose: editorLink.close })
          : null,
      ]);
  },
});

const Page = defineComponent({
  setup() {
    useBackCloses();

    return () =>
      h('div', { style: 'padding: 16px; display: grid; gap: 16px' }, [
        h(RouterLink, { to: { query: { id: 'one' } }, 'data-pick': '' }, () => 'Alerts'),
        router.currentRoute.value.query.id === undefined
          ? null
          : h(Detail),
      ]);
  },
});

createApp(Page).use(router).use(i18n).mount('#app');

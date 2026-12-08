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
import { flushPromises, mount } from '@vue/test-utils';
import { TooltipProvider } from 'reka-ui';
import { describe, expect, it } from 'vitest';
import { h, ref } from 'vue';

import { i18n } from '@/i18n';

import EditorFileList from '../EditorFileList.vue';

describe('EditorFileList', () => {
  it('puts the cursor in the name box as soon as New file opens it', async () => {
    const list = ref<InstanceType<typeof EditorFileList> | null>(null);
    const view = mount({
      setup: () =>
        () =>
          h(TooltipProvider, () =>
            h(EditorFileList, {
              ref: list,
              paths: ['main.ts'],
              active: 'main.ts',
              entry: 'main.ts',
              create: (path: string) =>
                path,
              rename: (_from: string, to: string) =>
                to,
              adding: false,
              problems: [],
            })),
    }, { attachTo: document.body, global: { plugins: [i18n] } });

    list.value?.startNew();
    await flushPromises();

    expect(document.activeElement).toBe(view.get('[data-editor-file-name]').element);
    view.unmount();
  });
});

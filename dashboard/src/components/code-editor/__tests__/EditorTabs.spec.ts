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
import { mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';

import { i18n } from '@/i18n';

import EditorTabs from '../EditorTabs.vue';

function render(closable: boolean, dirtyPaths: string[] = []) {
  return mount(EditorTabs, {
    props: {
      paths: ['main.ts', 'lib/util.ts'],
      closable,
      dirtyPaths,
      modelValue: 'main.ts',
    },
    global: { plugins: [i18n] },
  });
}

describe('EditorTabs', () => {
  it('closes a tab with its cross, named for the file, without selecting it', async () => {
    const view = render(true);
    const cross = view.get('[data-editor-tab="lib/util.ts"] [data-editor-tab-close]');

    expect(cross.attributes('title')).toBe('Close util.ts');
    await cross.trigger('click');

    expect(view.emitted('close')).toEqual([['lib/util.ts']]);
    expect(view.emitted('update:modelValue')).toBeUndefined();
  });

  // A real browser hands a click inside a button to the button, so a cross inside the tab never closed it.
  it('keeps the cross outside the tab button, so its click reaches it', () => {
    const view = render(true);

    expect(view.get('[data-editor-tab-close]').element.closest('[role="tab"]')).toBeNull();
  });

  it('closes the focused tab with the Delete key', async () => {
    const view = render(true);
    const tab = view.get('[data-editor-tab="lib/util.ts"] [role="tab"]');

    expect(tab.attributes('aria-keyshortcuts')).toBe('Delete');
    await tab.trigger('keydown', { key: 'Delete' });

    expect(view.emitted('close')).toEqual([['lib/util.ts']]);
  });

  it('closes a tab with a middle click', async () => {
    const view = render(true);

    await view.get('[data-editor-tab="main.ts"]').trigger('auxclick', { button: 1 });

    expect(view.emitted('close')).toEqual([['main.ts']]);
  });

  it('shows a dot on the tabs of unsaved files only, and drops it when the list empties', async () => {
    const view = render(true, ['lib/util.ts']);

    expect(view.get('[data-editor-tab="lib/util.ts"] [data-editor-tab-dirty]').attributes('aria-label')).toBe('Unsaved changes');
    expect(view.find('[data-editor-tab="main.ts"] [data-editor-tab-dirty]').exists()).toBe(false);

    await view.setProps({ dirtyPaths: [] });

    expect(view.find('[data-editor-tab-dirty]').exists()).toBe(false);
  });

  it('offers no close on the last tab, by cross or middle click', async () => {
    const view = render(false);

    expect(view.find('[data-editor-tab-close]').exists()).toBe(false);
    await view.get('[data-editor-tab="main.ts"]').trigger('auxclick', { button: 1 });

    expect(view.emitted('close')).toBeUndefined();
  });
});

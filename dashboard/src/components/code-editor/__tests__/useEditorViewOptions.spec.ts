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

import type * as monaco from 'monaco-editor/editor/editor.api.js';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { nextTick, shallowRef } from 'vue';
import { useEditorSettings, useEditorViewOptions } from '../useEditorViewOptions';

function fakeEditor() {
  const updateOptions = vi.fn<monaco.editor.IStandaloneCodeEditor['updateOptions']>();
  const setScrollLeft = vi.fn<monaco.editor.IStandaloneCodeEditor['setScrollLeft']>();
  const instance = {
    updateOptions,
    setScrollLeft,
  } as unknown as monaco.editor.IStandaloneCodeEditor;

  return {
    updateOptions,
    editor: shallowRef<monaco.editor.IStandaloneCodeEditor | undefined>(instance),
  };
}

function lastOptions(updateOptions: ReturnType<typeof vi.fn>): monaco.editor.IEditorOptions {
  return updateOptions.mock.calls.at(-1)?.[0];
}

function mount() {
  const { editor, updateOptions } = fakeEditor();
  const settings = useEditorSettings();

  useEditorViewOptions(editor, settings);

  return {
    settings,
    updateOptions,
  };
}

describe('the editor settings', () => {
  beforeEach(() => localStorage.clear());

  it('start from the defaults the editor always had', async () => {
    const { updateOptions } = mount();

    await nextTick();

    expect(lastOptions(updateOptions)).toMatchObject({
      fontSize: 14,
      lineHeight: 20,
      tabSize: 2,
      insertSpaces: true,
      wordWrap: 'off',
      lineNumbers: 'on',
      renderWhitespace: 'none',
      fontLigatures: false,
      stickyScroll: { enabled: true },
      bracketPairColorization: { enabled: true },
      minimap: { enabled: true },
    });
  });

  it('map each setting to its Monaco option, and the line height scales with the font size', async () => {
    const { settings, updateOptions } = mount();

    settings.fontSize.value = 18;
    settings.tabSize.value = 4;
    settings.indent.value = 'tabs';
    settings.wrap.value = true;
    settings.minimap.value = false;
    settings.lineNumbers.value = false;
    settings.whitespace.value = 'boundary';
    settings.stickyScroll.value = false;
    settings.bracketColors.value = false;
    settings.ligatures.value = true;
    await nextTick();

    expect(lastOptions(updateOptions)).toMatchObject({
      fontSize: 18,
      lineHeight: 26,
      tabSize: 4,
      insertSpaces: false,
      wordWrap: 'on',
      minimap: { enabled: false },
      lineNumbers: 'off',
      renderWhitespace: 'boundary',
      stickyScroll: { enabled: false },
      bracketPairColorization: { enabled: false },
      fontLigatures: true,
    });
  });

  it('survive a remount: the next open reads what the viewer chose', async () => {
    const first = mount();

    first.settings.fontSize.value = 16;
    first.settings.theme.value = 'light';
    first.settings.whitespace.value = 'all';
    await nextTick();

    const second = mount();

    await nextTick();

    expect(second.settings.fontSize.value).toBe(16);
    expect(second.settings.theme.value).toBe('light');
    expect(lastOptions(second.updateOptions)).toMatchObject({ fontSize: 16, renderWhitespace: 'all' });
  });

  it('still read the old wrap and minimap text of the server editor', async () => {
    localStorage.setItem('nnz.editor.wrap', 'on');
    localStorage.setItem('nnz.editor.minimap', 'off');

    const { settings, updateOptions } = mount();

    await nextTick();

    expect(settings.wrap.value).toBe(true);
    expect(settings.minimap.value).toBe(false);
    expect(lastOptions(updateOptions)).toMatchObject({ wordWrap: 'on', minimap: { enabled: false } });
  });

  it('go back to the defaults on reset', async () => {
    const { settings, updateOptions } = mount();

    settings.fontSize.value = 20;
    settings.theme.value = 'dark';
    settings.wrap.value = true;
    await nextTick();
    settings.reset();
    await nextTick();

    expect(settings.theme.value).toBe('match');

    expect(lastOptions(updateOptions)).toMatchObject({
      fontSize: 14,
      lineHeight: 20,
      wordWrap: 'off',
    });
  });
});

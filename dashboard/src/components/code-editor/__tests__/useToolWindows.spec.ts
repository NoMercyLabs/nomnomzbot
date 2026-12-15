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

import { beforeEach, describe, expect, it } from 'vitest';
import { nextTick } from 'vue';

import { useToolWindows } from '../useToolWindows';

describe('the tool windows inside the visual editor', () => {
  beforeEach(() => localStorage.clear());

  it('open the preview on the right the first time', () => {
    const windows = useToolWindows('embedded');

    expect(windows.right.value).toBe('aside');
    expect(windows.isOpen('aside')).toBe(true);
  });

  it('keep their own choice, apart from the code editor on the overlays page', async () => {
    localStorage.setItem('nnz.editor.tool.right', 'none');

    const embedded = useToolWindows('embedded');
    const standalone = useToolWindows();

    expect(embedded.right.value).toBe('aside');
    expect(standalone.right.value).toBeNull();

    embedded.toggle('aside');
    await nextTick();

    expect(localStorage.getItem('nnz.visualEditor.tool.right')).toBe('none');
    expect(localStorage.getItem('nnz.editor.tool.right')).toBe('none');
    expect(useToolWindows('embedded').right.value).toBeNull();
  });

  it('leave the code editor on the overlays page on its own keys', async () => {
    useToolWindows().open('search');
    await nextTick();

    expect(localStorage.getItem('nnz.editor.tool.left')).toBe('search');
    expect(localStorage.getItem('nnz.visualEditor.tool.left')).toBeNull();
  });
});

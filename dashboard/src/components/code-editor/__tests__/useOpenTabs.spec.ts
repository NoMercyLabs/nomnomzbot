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
// Stoney 2026-12-06: "make the editor not show all the tabs for files that have never been opened like a normal
// editor would". A tab exists once a file is opened, and stays until it is closed.
import { describe, expect, it } from 'vitest';
import { nextTick, ref } from 'vue';

import { useOpenTabs } from '../useOpenTabs';

function setup(files: string[] = ['main.ts', 'lib/a.ts', 'lib/b.ts']) {
  const active = ref<string>('main.ts');
  const available = ref<string[]>(files);
  const tabs = useOpenTabs(active, () => available.value);

  return {
    active,
    available,
    tabs,
  };
}

describe('useOpenTabs', () => {
  it('starts with only the file in view, not every file of the script', () => {
    const { tabs } = setup();

    expect(tabs.paths.value).toEqual(['main.ts']);
  });

  it('adds a tab when a file is opened, in the order they were opened, once each', async () => {
    const { active, tabs } = setup();

    active.value = 'lib/b.ts';
    await nextTick();
    active.value = 'lib/a.ts';
    await nextTick();
    active.value = 'lib/b.ts';
    await nextTick();

    expect(tabs.paths.value).toEqual(['main.ts', 'lib/b.ts', 'lib/a.ts']);
  });

  it('closing a background tab leaves the file in view alone', async () => {
    const { active, tabs } = setup();

    active.value = 'lib/a.ts';
    await nextTick();
    tabs.close('main.ts');

    expect(tabs.paths.value).toEqual(['lib/a.ts']);
    expect(active.value).toBe('lib/a.ts');
  });

  it('closing the tab in view shows the tab to its right, or else the one to its left', async () => {
    const { active, tabs } = setup();

    active.value = 'lib/a.ts';
    await nextTick();
    active.value = 'lib/b.ts';
    await nextTick();
    active.value = 'lib/a.ts';
    await nextTick();

    tabs.close('lib/a.ts');
    expect(active.value).toBe('lib/b.ts');

    tabs.close('lib/b.ts');
    expect(active.value).toBe('main.ts');
    expect(tabs.paths.value).toEqual(['main.ts']);
  });

  // The editor always shows a file, so the last tab stays.
  it('never closes the last tab', () => {
    const { active, tabs } = setup();

    expect(tabs.canClose.value).toBe(false);
    tabs.close('main.ts');

    expect(tabs.paths.value).toEqual(['main.ts']);
    expect(active.value).toBe('main.ts');
  });

  it('drops the tab of a deleted file and follows a rename in place', async () => {
    const { active, available, tabs } = setup();

    active.value = 'lib/a.ts';
    await nextTick();
    active.value = 'lib/b.ts';
    await nextTick();

    tabs.rename('lib/a.ts', 'lib/c.ts');
    available.value = ['main.ts', 'lib/c.ts'];

    expect(tabs.paths.value).toEqual(['main.ts', 'lib/c.ts']);
  });
});

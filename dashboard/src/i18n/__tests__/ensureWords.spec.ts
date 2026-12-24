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
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { computed, defineComponent } from 'vue';
import { useI18n } from 'vue-i18n';

import { ensureWords, i18n, setLocale } from '@/i18n';

type File = { default: Record<string, Record<string, string>> };

// A words file that arrives when the test says so, and at once after that.
function slowFile(page: string) {
  let arrive = (): void => undefined;

  const arrived = new Promise<void>((resolve) => {
    arrive = resolve;
  });

  const load = vi.fn<(locale: string) => Promise<File>>(async (locale) => {
    await arrived;

    return { default: { [page]: { title: `${page} words ${locale}` } } };
  });

  return { load, arrive } as const;
}

// Shows one key in each way a page does: in the template, in a computed text, by a te check and by i18n-t.
function show(key: string): VueWrapper {
  const Part = defineComponent({
    setup() {
      const { t, te } = useI18n();
      const text = computed(() => t(key));
      const known = computed(() => te(key));

      return {
        key,
        text,
        known,
      };
    },
    template: `<p>{{ $t(key) }}|{{ text }}|{{ known }}|<i18n-t :keypath="key" scope="global" /></p>`,
  });

  return mount(Part, { global: { plugins: [i18n] } });
}

beforeEach(async () => {
  await setLocale('en');
});

describe('ensureWords', () => {
  it('shows nothing while the words load, and the words on the open page when they arrive', async () => {
    const file = slowFile('lateOne');
    const loaded = ensureWords(file.load);
    const page = show('lateOne.title');

    expect(page.text()).toBe('||false|');

    file.arrive();
    await loaded;
    await flushPromises();

    const words = 'lateOne words en';

    expect(page.text()).toBe(`${words}|${words}|true|${words}`);
  });

  it('shows the words of the chosen language', async () => {
    await setLocale('nl');

    const file = slowFile('lateTwo');
    const page = show('lateTwo.title');
    const loaded = ensureWords(file.load);

    file.arrive();
    await loaded;
    await flushPromises();

    expect(page.text()).toContain('lateTwo words nl');
    expect(page.text()).not.toContain('lateTwo words en');
  });

  it('loads a file once, however many parts of the page ask for it', async () => {
    const file = slowFile('lateThree');
    const all = Promise.all([ensureWords(file.load), ensureWords(file.load)]);

    file.arrive();
    await all;
    await ensureWords(file.load);

    expect(file.load).toHaveBeenCalledTimes(1);
  });

  it('still shows a key that has no words, also after a load that failed', async () => {
    const broken = vi.fn<(locale: string) => Promise<File>>()
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValue({ default: {} });

    await expect(ensureWords(broken)).rejects.toThrow('offline');

    expect(show('nobody.wroteThis').text()).toContain('nobody.wroteThis|nobody.wroteThis|false');
  });

  it('tries again after a load that failed', async () => {
    const load = vi.fn<(locale: string) => Promise<File>>()
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValue({ default: { lateFour: { title: 'Back' } } });

    await expect(ensureWords(load)).rejects.toThrow('offline');
    await ensureWords(load);

    expect(show('lateFour.title').text()).toContain('Back|Back|true');
  });
});

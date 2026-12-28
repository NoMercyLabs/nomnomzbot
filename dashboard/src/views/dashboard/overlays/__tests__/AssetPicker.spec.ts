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
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import type { ChannelAsset, NewAsset } from '@/api/assets';
import { i18n } from '@/i18n';
import type { JsonObject } from '@/lib/json';

import { assetKindOf, freeAssetName } from '../components/assetLink';
import SettingGroup from '../components/SettingGroup.vue';
import en from '../i18n/en.json';

const bot = vi.hoisted(() => ({
  assets: [] as unknown[],
  upload: vi.fn<(file: NewAsset) => Promise<ChannelAsset>>(),
}));

vi.mock('@/api/assets', () => ({
  useAssets: () => ({
    data: ref(bot.assets),
    error: ref(null),
    isPending: ref(false),
    isError: ref(false),
  }),
  useUploadAsset: () => ({ mutateAsync: bot.upload, isPending: ref(false) }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => true }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

const link = (name: string): string => `/api/v1/assets/file/c1/${name}`;

const asset = (name: string, displayName: string, kind: string): ChannelAsset => ({
  id: name,
  name,
  displayName,
  kind,
  mimeType: kind === 'image'
    ? 'image/png'
    : 'audio/mpeg',
  sizeBytes: 1000,
  createdAt: '2026-12-07T00:00:00Z',
  url: `${link(name)}?v=1`,
});

beforeAll(() => {
  i18n.global.mergeLocaleMessage('en', en);
});

beforeEach(() => {
  bot.assets = [
    asset('bsod-winxp', 'XP start-up', 'audio'),
    asset('bsod-vista', 'Vista start-up', 'audio'),
    asset('bsod-qr', 'QR code', 'image'),
  ];

  bot.upload.mockReset();
});

let mounted: VueWrapper | null = null;

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

function mountGroup(value: JsonObject): VueWrapper {
  mounted = mount(SettingGroup, {
    attachTo: document.body,
    props: { value },
    global: { plugins: [i18n] },
  });

  return mounted;
}

async function open(key: string): Promise<void> {
  document.body
    .querySelector<HTMLButtonElement>(`[data-group-key="${key}"] [role="combobox"]`)!
    .click();

  await flushPromises();
}

const offered = (): (string | undefined)[] =>
  [...document.body.querySelectorAll<HTMLElement>('[data-asset-option]')].map(
    (row) => row.dataset.assetOption,
  );

describe('a setting that holds a file link', () => {
  it('shows the name of the file, never its link', () => {
    const group = mountGroup({ winXpStartupSoundUrl: link('bsod-winxp') });

    expect(group.text()).toContain('Windows XP startup sound');
    expect(group.text()).not.toContain('link');
    expect(group.text()).toContain('XP start-up');
    expect(group.html()).not.toContain('value="/api/');
  });

  it('offers only sounds for a sound and saves the file link without its version', async () => {
    const group = mountGroup({ winXpStartupSoundUrl: link('bsod-winxp') });

    await open('winXpStartupSoundUrl');
    expect(offered()).toEqual(['bsod-winxp', 'bsod-vista']);

    document.body.querySelector<HTMLElement>('[data-asset-option="bsod-vista"]')!.click();
    await flushPromises();

    expect(group.emitted('update')).toEqual([[{ winXpStartupSoundUrl: link('bsod-vista') }]]);
  });

  it('offers only images for an image', async () => {
    mountGroup({ qrImageUrl: '' });

    await open('qrImageUrl');

    expect(offered()).toEqual(['bsod-qr']);
  });

  it('keeps a link from another site and can clear it', async () => {
    const group = mountGroup({ featherImageUrl: 'https://cdn.example/feather.png' });

    expect(group.text()).toContain('cdn.example');

    await open('featherImageUrl');
    document.body.querySelector<HTMLElement>('[data-asset-clear]')!.click();
    await flushPromises();

    expect(group.emitted('update')).toEqual([[{ featherImageUrl: '' }]]);
  });

  it('uploads a new file under a name that replaces nothing, and picks it', async () => {
    bot.upload.mockImplementation((file: NewAsset) =>
      Promise.resolve(asset(file.name, file.displayName, 'image')));

    const group = mountGroup({ qrImageUrl: '' });
    const input = group.get('input[type="file"]').element as HTMLInputElement;
    const file = new File(['x'], 'bsod qr.png', { type: 'image/png' });

    Object.defineProperty(input, 'files', { value: [file] });
    input.dispatchEvent(new Event('change'));
    await flushPromises();

    expect(bot.upload).toHaveBeenCalledWith({
      file,
      name: 'bsod-qr-2',
      displayName: 'bsod qr',
    });

    expect(group.emitted('update')).toEqual([[{ qrImageUrl: link('bsod-qr-2') }]]);
  });

  it('refuses an upload of the other kind with a reason, and keeps the setting', async () => {
    bot.upload.mockResolvedValue(asset('song', 'song', 'audio'));
    const group = mountGroup({ qrImageUrl: link('bsod-qr') });
    const input = group.get('input[type="file"]').element as HTMLInputElement;

    Object.defineProperty(input, 'files', {
      value: [new File(['x'], 'song.mp3', { type: 'audio/mpeg' })],
    });

    input.dispatchEvent(new Event('change'));
    await flushPromises();

    expect(bot.upload).not.toHaveBeenCalled();
    expect(group.emitted('update')).toBeUndefined();
    expect(group.get('[role="alert"]').text()).toContain('image');
  });
});

describe('which settings hold a file link', () => {
  it.each([
    ['winXpStartupSoundUrl', '', 'audio'],
    ['qrImageUrl', '', 'image'],
    ['logoUrl', 'https://cdn.example/a.webp?x=1', 'image'],
    ['jingle', 'https://cdn.example/a.mp3', 'audio'],
    ['website', 'https://nomercy.tv', null],
    ['easing', 'ease-out', null],
  ])('%s with "%s" is %s', (key, value, kind) => {
    expect(assetKindOf(key, value)).toBe(kind);
  });

  it('keeps a file name inside the 50 characters the bot allows', () => {
    const long = 'a'.repeat(60);

    expect(freeAssetName(`${long}.png`, ['a'.repeat(50)])).toBe(`${'a'.repeat(48)}-2`);
    expect(freeAssetName('é?.png', [])).toBe('file');
  });
});

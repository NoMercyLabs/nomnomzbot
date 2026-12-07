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

import { mount, type VueWrapper } from '@vue/test-utils';
import { siDiscord } from 'simple-icons';
import { describe, expect, it } from 'vitest';

import PlatformLogo from '@/components/layout/PlatformLogo.vue';

// The address the build gives each file; a small one becomes a data link without its name.
const addresses = import.meta.glob<string>('/src/assets/brands/*', { eager: true, import: 'default' });

function addressOf(name: string): string | undefined {
  const path = Object.keys(addresses).find((key) => key.includes(`/${name}.`));

  return path && addresses[path];
}

function fillOf(platform: string): string | undefined {
  const wrapper: VueWrapper = mount(PlatformLogo, { props: { platform } });

  return wrapper.find('svg').attributes('fill');
}

function filesOf(platform: string): (string | undefined)[] {
  const wrapper: VueWrapper = mount(PlatformLogo, { props: { platform } });

  return wrapper.findAll('image').map((image) => image.attributes('href'));
}

// Stoney 2026-10-13 (translated from Dutch): "please use the platform colors".
describe('the platform logo', () => {
  // Stoney 2026-12-07: "add those logos according to the brand guidelines for all of them".
  it.each([
    'twitch',
    'kick',
    'youtube',
    'obs',
    'shopify',
    'kofi',
    'buymeacoffee',
    'streamlabs',
    'streamelements',
    'tipeee',
    'pally',
    'donordrive',
    'treatstream',
  ])('shows the own file of %s, with no color of ours', (platform) => {
    expect(addressOf(platform)).toBeTruthy();
    expect(filesOf(platform)).toEqual([addressOf(platform)]);
    expect(fillOf(platform)).toBeUndefined();
  });

  it.each(['spotify', 'fourthwall'])('shows %s in white on dark and in black on light', (platform) => {
    expect(addressOf(`${platform}-white`)).toBeTruthy();
    expect(filesOf(platform)).toEqual([addressOf(`${platform}-white`), addressOf(`${platform}-black`)]);
  });

  it('paints Discord in its own brand color', () => {
    expect(fillOf('discord')).toBe(`#${siDiscord.hex}`);
  });

  it('draws a black-and-white brand in the text color, so it shows on dark and light', () => {
    expect(fillOf('x')).toBe('currentColor');
    expect(fillOf('twitter')).toBe('currentColor');
    expect(fillOf('patreon')).toBe('currentColor');
  });

  it('takes the text color on a filled button', () => {
    const wrapper: VueWrapper = mount(PlatformLogo, { props: { platform: 'twitch', mono: true } });

    expect(wrapper.find('svg').attributes('fill')).toBe('currentColor');
  });

  it('draws nothing for a platform it has no logo for', () => {
    const wrapper: VueWrapper = mount(PlatformLogo, { props: { platform: 'myspace' } });

    expect(wrapper.find('svg').exists()).toBe(false);
  });
});

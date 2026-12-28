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
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref, type Component } from 'vue';

import { i18n } from '@/i18n';

import AdminAudioAssetsPanel from '../components/AdminAudioAssetsPanel.vue';
import FeatureFlagOverrides from '../components/FeatureFlagOverrides.vue';
import TenantMembersPanel from '../components/TenantMembersPanel.vue';
import TenantsTable from '../components/TenantsTable.vue';
import en from '../i18n/en.json';

const feeds = vi.hoisted(() => ({
  members: [] as unknown[],
  overrides: [] as unknown[],
  audio: [] as unknown[],
}));

vi.mock('@/composables/usePlatformCan', () => ({
  usePlatformCan: () => ({ known: { value: true }, can: () => false }),
}));

vi.mock('@/api/adminBilling', () => ({
  useBillingTiers: () => ({ data: ref([]) }),
}));

vi.mock('@/api/adminTenants', () => ({
  useTenantMembers: () => ({
    data: ref({ data: feeds.members }),
    error: ref(null),
    isPending: ref(false),
    isError: ref(false),
    refetch: vi.fn<() => void>(),
  }),
}));

vi.mock('@/api/adminFeatureFlags', () => ({
  useAdminFeatureFlagOverrides: () => ({
    data: ref(feeds.overrides),
    error: ref(null),
    isPending: ref(false),
    isError: ref(false),
    refetch: vi.fn<() => void>(),
  }),
  useSetFlagOverride: () => ({ mutate: vi.fn<() => void>(), isPending: ref(false) }),
  useDeleteFlagOverride: () => ({ mutate: vi.fn<() => void>(), isPending: ref(false) }),
}));

vi.mock('@/api/adminContent', () => ({
  useAudioAssets: () => ({
    data: ref(feeds.audio),
    error: ref(null),
    isPending: ref(false),
    isError: ref(false),
    refetch: vi.fn<() => void>(),
  }),
  useUploadAudioAsset: () => ({ mutateAsync: vi.fn<() => Promise<void>>(), isPending: ref(false) }),
  useDeleteAudioAsset: () => ({ mutateAsync: vi.fn<() => Promise<void>>(), isPending: ref(false) }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  localStorage.clear();
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
});

async function open(view: Component, props: Record<string, unknown>): Promise<VueWrapper> {
  mounted = mount(view, { props, global: { plugins: [i18n, createPinia()] } });
  await flushPromises();

  return mounted;
}

function order(view: VueWrapper, rowSelector: string, names: readonly string[]): string[] {
  return view.findAll(rowSelector).map((row) => names.find((name) => row.text().includes(name)) ?? '');
}

async function choose(view: VueWrapper, label: string): Promise<void> {
  const segment = view
    .findAll('[data-list-sort] [data-segmented] button')
    .find((button) => button.text() === label);

  await segment!.trigger('click');
  await flushPromises();
}

const names = ['Alpha', 'Bravo', 'Charlie'];
const t = (key: string): string => i18n.global.t(key);

describe('the tenants table sort', () => {
  const tenant = (name: string, createdAt: string, lastActive: string | null) => ({
    userId: name,
    displayName: name,
    login: name.toLowerCase(),
    kind: 'viewer',
    platforms: [],
    lastActive,
    createdAt,
    channel: null,
    channels: [],
  });
  const rows = [
    tenant('Alpha', '2026-10-01T10:00:00Z', '2026-10-05T10:00:00Z'),
    tenant('Bravo', '2026-12-01T10:00:00Z', null),
    tenant('Charlie', '2026-11-01T10:00:00Z', '2026-12-05T10:00:00Z'),
  ];

  it('shows the newest tenant first, then reorders by person and last activity', async () => {
    const view = await open(TenantsTable, { rows, selectedId: '' });

    expect(order(view, '[data-tenant-row]', names)).toEqual(['Bravo', 'Charlie', 'Alpha']);

    await choose(view, t('dashboard.admin.tenants.columns.person'));
    expect(order(view, '[data-tenant-row]', names)).toEqual(['Alpha', 'Bravo', 'Charlie']);

    await choose(view, t('dashboard.admin.tenants.columns.lastActive'));
    expect(order(view, '[data-tenant-row]', names)).toEqual(['Charlie', 'Alpha', 'Bravo']);
  });
});

describe('the tenant members panel sort', () => {
  const member = (displayName: string, relation: string) => ({
    userId: displayName,
    username: displayName.toLowerCase(),
    displayName,
    relation,
  });

  it('shows A to Z, then reorders by role', async () => {
    feeds.members = [member('Charlie', 'owner'), member('Alpha', 'viewer'), member('Bravo', 'member')];
    const view = await open(TenantMembersPanel, { tenantId: 't1' });

    expect(order(view, '[data-member-row]', names)).toEqual(['Alpha', 'Bravo', 'Charlie']);

    await choose(view, t('dashboard.admin.tenants.members.sort.relation'));
    expect(order(view, '[data-member-row]', names)).toEqual(['Bravo', 'Charlie', 'Alpha']);
  });
});

describe('the feature flag overrides sort', () => {
  const override = (channelName: string, updatedAt: string) => ({
    flagKey: 'flag',
    broadcasterId: channelName,
    channelName,
    isEnabled: true,
    reason: null,
    expiresAt: null,
    updatedAt,
  });

  it('shows A to Z, then the most recently edited first', async () => {
    feeds.overrides = [
      override('Charlie', '2026-12-02T10:00:00Z'),
      override('Alpha', '2026-12-01T10:00:00Z'),
      override('Bravo', '2026-12-03T10:00:00Z'),
    ];

    const view = await open(FeatureFlagOverrides, { flagKey: 'flag' });

    expect(order(view, '[data-override]', names)).toEqual(['Alpha', 'Bravo', 'Charlie']);

    await choose(view, t('listSort.keys.updated'));
    expect(order(view, '[data-override]', names)).toEqual(['Bravo', 'Charlie', 'Alpha']);
  });
});

describe('the audio library sort', () => {
  const asset = (displayName: string, sizeBytes: number, createdAt: string) => ({
    id: displayName,
    displayName,
    fileName: `${displayName.length}.mp3`,
    sizeBytes,
    createdAt,
    usedByTemplates: [],
  });

  it('shows A to Z, then the newest and the largest first', async () => {
    feeds.audio = [
      asset('Charlie', 900, '2026-11-01T10:00:00Z'),
      asset('Alpha', 500, '2026-10-01T10:00:00Z'),
      asset('Bravo', 10, '2026-12-01T10:00:00Z'),
    ];

    const view = await open(AdminAudioAssetsPanel, {});

    expect(order(view, '[data-audio-row]', names)).toEqual(['Alpha', 'Bravo', 'Charlie']);

    await choose(view, t('listSort.keys.created'));
    expect(order(view, '[data-audio-row]', names)).toEqual(['Bravo', 'Charlie', 'Alpha']);

    await choose(view, t('dashboard.admin.content.audio.sort.size'));
    expect(order(view, '[data-audio-row]', names)).toEqual(['Charlie', 'Alpha', 'Bravo']);
  });
});

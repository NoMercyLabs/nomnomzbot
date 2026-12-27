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
import { beforeEach, describe, expect, it, vi } from 'vitest';

import type { AdminScheduledJob, AdminWebhookDelivery } from '@/api/adminActivity';
import { i18n } from '@/i18n';

import ProviderCredentialRow from '../components/ProviderCredentialRow.vue';
import ScheduledJobsTable from '../components/ScheduledJobsTable.vue';
import WebhookDeliveriesTable from '../components/WebhookDeliveriesTable.vue';

// The keys the signed-in admin holds; each case sets this before it mounts.
const held: { keys: string[] } = { keys: [] };

vi.mock('@/api/auth', () => ({
  useCurrentUser: () => ({
    data: { value: { isAdmin: true, platformPermissions: held.keys } },
  }),
}));

vi.mock('@/api/adminProviders', () => ({
  useSaveProviderCredential: () => ({
    mutateAsync: vi.fn<() => void>(),
    isPending: { value: false },
  }),
  useClearProviderCredential: () => ({
    mutateAsync: vi.fn<() => void>(),
    isPending: { value: false },
  }),
}));

const global = { plugins: [i18n] };

const job = {
  id: 'j1',
  broadcasterId: 'b1',
  channelDisplayName: 'Stoney_Eagle',
  pipelineId: 'p1',
  pipelineName: 'Voice swap revert',
  pipelineExists: true,
  status: 'failed',
  displayState: 'failed',
  dueAt: '2026-10-01T10:00:00Z',
  createdAt: '2026-10-01T09:00:00Z',
  firedAt: null,
  triggeredByDisplayName: 'viewer_one',
  canRetry: true,
} as const satisfies AdminScheduledJob;

const delivery = {
  id: 7,
  broadcasterId: 'b1',
  endpointId: 'e1',
  endpointName: 'Discord hook',
  eventType: 'stream.online',
  status: 'failed',
  responseCode: 500,
  durationMs: 40,
  attempt: 1,
  createdAt: '2026-10-01T10:00:00Z',
  error: 'boom',
  endpointCanReplay: true,
} as const satisfies AdminWebhookDelivery;

const credential = {
  provider: 'twitch',
  supported: true,
  appDecisionRecorded: true,
  clientId: 'abc123',
  clientIdSource: 'database',
  secretSource: 'database',
  apiKeySource: null,
};

describe('admin action buttons need the matching platform key', () => {
  beforeEach(() => {
    held.keys = [];
  });

  it('shows the scheduled job retry button only with iam:manage', () => {
    const props = { rows: [job], retrying: false };

    const without = mount(ScheduledJobsTable, { props, global });

    expect(without.find('[data-job-row] button').exists()).toBe(false);

    held.keys = ['iam:manage'];
    const withKey = mount(ScheduledJobsTable, { props, global });

    expect(withKey.findAll('[data-job-row] button')).toHaveLength(1);
  });

  it('shows the webhook replay button only with iam:manage', async () => {
    const props = { rows: [delivery], replaying: false };

    const without = mount(WebhookDeliveriesTable, { props, global });

    expect(without.find('[data-delivery-row] button').exists()).toBe(false);

    held.keys = ['iam:manage'];
    const withKey = mount(WebhookDeliveriesTable, { props, global });

    expect(withKey.findAll('[data-delivery-row] button')).toHaveLength(1);

    await withKey.find('[data-delivery-row] button').trigger('click');

    expect(withKey.emitted('replay')).toEqual([[delivery]]);
  });

  it('shows the provider Edit button only with iam:manage', () => {
    const props = { credential };

    const without = mount(ProviderCredentialRow, { props, global });

    expect(without.find('[data-action="edit-credentials"]').exists()).toBe(false);

    held.keys = ['iam:manage'];
    const withKey = mount(ProviderCredentialRow, { props, global });

    expect(withKey.find('[data-action="edit-credentials"]').exists()).toBe(true);
  });
});

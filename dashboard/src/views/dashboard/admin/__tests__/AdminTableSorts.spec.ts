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

import { VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import type { Component } from 'vue';

import { queryClient } from '@/api/queryClient';
import { i18n } from '@/i18n';

import AuditTable from '../components/AuditTable.vue';
import ChannelRunsTable from '../components/ChannelRunsTable.vue';
import ErrorBudgetTable from '../components/ErrorBudgetTable.vue';
import ScheduledJobsTable from '../components/ScheduledJobsTable.vue';
import TenantUsageTable from '../components/TenantUsageTable.vue';
import WebhookDeliveriesTable from '../components/WebhookDeliveriesTable.vue';
import en from '../i18n/en.json';

let mounted: VueWrapper | null = null;

beforeEach(() => {
  localStorage.clear();
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
});

async function open(table: Component, props: Record<string, unknown>): Promise<VueWrapper> {
  mounted = mount(table, {
    props,
    global: { plugins: [i18n, createPinia(), [VueQueryPlugin, { queryClient }]] },
  });

  await flushPromises();

  return mounted;
}

// The names in the order the rows show, found by the text each row carries.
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

async function flip(view: VueWrapper): Promise<void> {
  await view.find('[data-list-sort-flip]').trigger('click');
  await flushPromises();
}

describe('the audit table sort', () => {
  const entry = (
    id: number,
    principalType: string,
    permission: string,
    outcome: string,
    occurredAt: string,
  ) => ({
    id,
    principalId: `p${id}`,
    principalType,
    permission,
    outcome,
    occurredAt,
    breakGlass: false,
  });
  const names = ['perm-a', 'perm-b', 'perm-c'];
  const rows = [
    entry(1, 'Employee', 'perm-b', 'Allowed', '2026-10-01T10:00:00Z'),
    entry(2, 'Service', 'perm-c', 'Allowed', '2026-10-03T10:00:00Z'),
    entry(3, 'Agent', 'perm-a', 'Denied', '2026-10-02T10:00:00Z'),
  ];
  const label = (key: string): string => i18n.global.t(`dashboard.admin.audit.columns.${key}`);

  it('shows the newest first, then reorders by principal, permission and outcome', async () => {
    const view = await open(AuditTable, { rows });

    expect(order(view, '[data-audit-row]', names)).toEqual(['perm-c', 'perm-a', 'perm-b']);

    await choose(view, label('principal'));
    expect(order(view, '[data-audit-row]', names)).toEqual(['perm-a', 'perm-b', 'perm-c']);

    await choose(view, label('permission'));
    expect(order(view, '[data-audit-row]', names)).toEqual(['perm-a', 'perm-b', 'perm-c']);

    await choose(view, label('outcome'));
    expect(order(view, '[data-audit-row]', names)).toEqual(['perm-b', 'perm-c', 'perm-a']);

    await flip(view);
    expect(order(view, '[data-audit-row]', names)).toEqual(['perm-a', 'perm-b', 'perm-c']);
  });
});

describe('the error budget table sort', () => {
  const budget = (name: string, attempts: number, errors: number, errorRate: number | null) => ({
    broadcasterId: name,
    channelDisplayName: name,
    attempts,
    errors,
    errorRate,
    budgetRemainingFraction: 0.5,
  });
  const names = ['Alpha', 'Bravo', 'Charlie'];
  const rows = [
    budget('Charlie', 10, 5, 0.5),
    budget('Alpha', 100, 1, 0.01),
    budget('Bravo', 50, 9, null),
  ];
  const label = (key: string): string => i18n.global.t(`dashboard.admin.errorBudget.columns.${key}`);

  it('shows A to Z, then the most attempts, errors and the highest rate first', async () => {
    const view = await open(ErrorBudgetTable, { rows });

    expect(order(view, '[data-budget-row]', names)).toEqual(['Alpha', 'Bravo', 'Charlie']);

    await choose(view, label('attempts'));
    expect(order(view, '[data-budget-row]', names)).toEqual(['Alpha', 'Bravo', 'Charlie']);

    await choose(view, label('errors'));
    expect(order(view, '[data-budget-row]', names)).toEqual(['Bravo', 'Charlie', 'Alpha']);

    await choose(view, label('rate'));
    expect(order(view, '[data-budget-row]', names)).toEqual(['Charlie', 'Alpha', 'Bravo']);
  });
});

describe('the scheduled jobs table sort', () => {
  const job = (id: string, channel: string, displayState: string, dueAt: string) => ({
    id,
    broadcasterId: id,
    channelDisplayName: channel,
    pipelineExists: true,
    pipelineName: 'Pipe',
    displayState,
    dueAt,
    firedAt: null,
    triggeredByDisplayName: 'viewer',
    canRetry: false,
  });
  const names = ['Alpha', 'Bravo', 'Charlie'];
  const rows = [
    job('1', 'Bravo', 'succeeded', '2026-10-02T10:00:00Z'),
    job('2', 'Charlie', 'failed', '2026-10-03T10:00:00Z'),
    job('3', 'Alpha', 'running', '2026-10-01T10:00:00Z'),
  ];
  const label = (key: string): string => i18n.global.t(`dashboard.admin.scheduledJobs.columns.${key}`);

  it('shows the latest due first, then reorders by channel and state', async () => {
    const view = await open(ScheduledJobsTable, { rows, retrying: false });

    expect(order(view, '[data-job-row]', names)).toEqual(['Charlie', 'Bravo', 'Alpha']);

    await choose(view, label('channel'));
    expect(order(view, '[data-job-row]', names)).toEqual(['Alpha', 'Bravo', 'Charlie']);

    await choose(view, label('state'));
    expect(order(view, '[data-job-row]', names)).toEqual(['Charlie', 'Alpha', 'Bravo']);
  });
});

describe('the webhook deliveries table sort', () => {
  const delivery = (
    id: number,
    endpointName: string,
    status: string,
    attempt: number,
    createdAt: string,
  ) => ({
    id,
    endpointName,
    endpointCanReplay: false,
    eventType: 'x.y',
    status,
    attempt,
    createdAt,
    responseCode: null,
    durationMs: null,
    error: null,
  });
  const names = ['Alpha', 'Bravo', 'Charlie'];
  const rows = [
    delivery(1, 'Bravo', 'succeeded', 1, '2026-10-02T10:00:00Z'),
    delivery(2, 'Charlie', 'failed', 3, '2026-10-03T10:00:00Z'),
    delivery(3, 'Alpha', 'failed', 2, '2026-10-01T10:00:00Z'),
  ];
  const label = (key: string): string => i18n.global.t(`dashboard.admin.webhookDeliveries.columns.${key}`);

  it('shows the newest first, then reorders by endpoint, status and attempt', async () => {
    const view = await open(WebhookDeliveriesTable, { rows, replaying: false });

    expect(order(view, '[data-delivery-row]', names)).toEqual(['Charlie', 'Bravo', 'Alpha']);

    await choose(view, label('endpoint'));
    expect(order(view, '[data-delivery-row]', names)).toEqual(['Alpha', 'Bravo', 'Charlie']);

    await choose(view, label('status'));
    expect(order(view, '[data-delivery-row]', names)).toEqual(['Charlie', 'Alpha', 'Bravo']);

    await choose(view, label('attempt'));
    expect(order(view, '[data-delivery-row]', names)).toEqual(['Charlie', 'Alpha', 'Bravo']);
  });
});

describe('the tenant usage table sort', () => {
  const usage = (name: string, periodStart: string, ttsCharacterCount: number) => ({
    broadcasterId: name,
    channelDisplayName: name,
    periodStart,
    periodEnd: '2026-12-31T00:00:00Z',
    ttsCharacterCount,
    metrics: [],
    unpricedUnitKeys: [],
    totalCostsByCurrency: [],
  });
  const names = ['Alpha', 'Bravo', 'Charlie'];
  const rows = [
    usage('Charlie', '2026-10-01T00:00:00Z', 50),
    usage('Alpha', '2026-12-01T00:00:00Z', 10),
    usage('Bravo', '2026-11-01T00:00:00Z', 900),
  ];
  const label = (key: string): string => i18n.global.t(`dashboard.admin.tenantUsage.columns.${key}`);

  it('shows A to Z, then the newest period and the most speech first', async () => {
    const view = await open(TenantUsageTable, { rows });

    expect(order(view, '[data-usage-row]', names)).toEqual(['Alpha', 'Bravo', 'Charlie']);

    await choose(view, label('period'));
    expect(order(view, '[data-usage-row]', names)).toEqual(['Alpha', 'Bravo', 'Charlie']);

    await choose(view, label('tts'));
    expect(order(view, '[data-usage-row]', names)).toEqual(['Bravo', 'Charlie', 'Alpha']);
  });
});

describe('the channel runs table sort', () => {
  const run = (
    id: number,
    pipelineName: string,
    status: string,
    durationMs: number,
    startedAt: string,
  ) => ({
    id,
    pipelineName,
    status,
    durationMs,
    startedAt,
    triggerKind: 'chat',
    triggeredByName: null,
    hostCallCount: 0,
    failureKind: null,
    errorMessage: null,
  });
  const names = ['Alpha', 'Bravo', 'Charlie'];
  // cspell:ignore Cancelled (the API wire value of a run status)
  const rows = [
    run(1, 'Bravo', 'Success', 500, '2026-10-02T10:00:00Z'),
    run(2, 'Charlie', 'Failed', 100, '2026-10-03T10:00:00Z'),
    run(3, 'Alpha', 'Cancelled', 900, '2026-10-01T10:00:00Z'),
  ];
  const label = (key: string): string => i18n.global.t(`dashboard.admin.console.runs.columns.${key}`);

  it('shows the newest first, then reorders by status and the longest duration', async () => {
    const view = await open(ChannelRunsTable, { rows });

    expect(order(view, '[data-run-row]', names)).toEqual(['Charlie', 'Bravo', 'Alpha']);

    await choose(view, label('status'));
    expect(order(view, '[data-run-row]', names)).toEqual(['Alpha', 'Charlie', 'Bravo']);

    await choose(view, label('duration'));
    expect(order(view, '[data-run-row]', names)).toEqual(['Alpha', 'Bravo', 'Charlie']);
  });
});

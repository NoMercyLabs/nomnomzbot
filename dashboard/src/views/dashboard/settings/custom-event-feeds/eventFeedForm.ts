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

import {
  eventFeedKinds,
  type EventFeed,
  type EventFeedDraft,
  type EventFeedPreset,
} from '@/api/customEventFeeds';

import type { FieldRow } from './components/FieldMapEditor.vue';

export type FeedSort = 'name' | 'received';

type Kind = (typeof eventFeedKinds)[number];

export const noPreset = '__none__';

const defaultInterval = 30;

export type EventFeedForm = {
  displayName: string;
  name: string;
  kind: Kind;
  presetKey: string;
  endpointUrl: string;
  // Never filled from the server: an empty secret keeps the saved one.
  authSecret: string;
  interval: string;
  fields: FieldRow[];
};

function kindOf(value: string | undefined): Kind {
  return eventFeedKinds.find((candidate) => candidate === value) ?? 'poll';
}

export function feedForm(feed: EventFeed | null) {
  return {
    displayName: feed?.displayName ?? '',
    name: feed?.name ?? '',
    kind: kindOf(feed?.sourceKind),
    presetKey: feed?.presetKey ?? noPreset,
    endpointUrl: feed?.endpointUrl ?? '',
    authSecret: '',
    interval: String(feed?.pollIntervalSeconds ?? defaultInterval),
    fields: fieldRows(feed?.fieldMap ?? {}),
  } as const satisfies EventFeedForm;
}

function fieldRows(map: Record<string, string>): FieldRow[] {
  return Object.entries(map).map(([name, path]) => ({ name, path }));
}

// Picking a service fills in its address and its fields; "None" keeps what stands there.
export function withPreset(
  form: EventFeedForm,
  key: string,
  presets: readonly EventFeedPreset[],
) {
  const preset = presets.find((candidate) => candidate.key === key);

  if (preset === undefined)
    return { ...form, presetKey: noPreset } as const satisfies EventFeedForm;

  return {
    ...form,
    presetKey: preset.key,
    endpointUrl: preset.endpointUrl ?? '',
    fields: fieldRows(preset.fieldMap),
  } as const satisfies EventFeedForm;
}

// A row with an empty name or path is not a field yet, so it is not sent.
function fieldMap(fields: readonly FieldRow[]): Record<string, string> {
  const filled = fields
    .map((row) => [row.name.trim(), row.path.trim()] as const satisfies readonly [string, string])
    .filter(([name, path]) => name !== '' && path !== '');

  return Object.fromEntries(filled);
}

export function feedDraft(form: EventFeedForm, isEnabled: boolean) {
  const address = form.kind === 'push'
    ? ''
    : form.endpointUrl.trim();

  return {
    name: form.name.trim(),
    displayName: form.displayName.trim(),
    sourceKind: form.kind,
    presetKey: form.presetKey === noPreset
      ? null
      : form.presetKey,
    endpointUrl: address || null,
    authSecret: form.authSecret || null,
    fieldMap: fieldMap(form.fields),
    pollIntervalSeconds: form.kind === 'poll'
      ? Number(form.interval)
      : null,
    isEnabled,
  } as const satisfies EventFeedDraft;
}

export function isNamed(form: EventFeedForm): boolean {
  return form.name.trim() !== '' && form.displayName.trim() !== '';
}

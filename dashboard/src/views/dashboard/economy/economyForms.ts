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

import type {
  CatalogItem,
  CatalogItemChange,
  LeaderboardConfig,
  LeaderboardConfigChange,
  SavingsJar,
  SavingsJarChange,
} from '@/api/economy';
import { boundTarget, sameTarget, targetToWire, type PickedTarget } from '@/lib/bindingTarget';

// What the fields of a store item, a jar and a leaderboard hold. The New dialog and the editor beside the list
// share them. An empty number field means "no limit".
export type OptionalNumber = number | '';

export type CatalogForm = {
  name: string;
  description: string;
  sinkType: string;
  cost: number;
  iconUrl: string;
  permission: string;
  target: PickedTarget | null;
  cooldown: number;
  cooldownPerUser: boolean;
  stockLimit: OptionalNumber;
  perStream: OptionalNumber;
  sortOrder: number;
};

export type JarForm = {
  name: string;
  description: string;
  goal: OptionalNumber;
  iconUrl: string;
  maxWithdrawal: OptionalNumber;
};

export type LeaderboardForm = {
  metric: string;
  scope: string;
  period: string;
  topN: number;
  jarId: string;
};

export function optionalNumber(value: number | string | null | undefined): OptionalNumber {
  return value === null || value === undefined
    ? ''
    : Number(value);
}

export function numberOrNull(value: OptionalNumber): number | null {
  return value === ''
    ? null
    : value;
}

export function catalogForm(item: CatalogItem | null) {
  return {
    name: item?.name ?? '',
    description: item?.description ?? '',
    sinkType: item?.sinkType ?? '',
    cost: Number(item?.cost ?? 0),
    iconUrl: item?.iconUrl ?? '',
    permission: item?.permission ?? 'Everyone',
    target: boundTarget(item?.target, item?.pipelineId),
    cooldown: Number(item?.cooldownSeconds ?? 0),
    cooldownPerUser: item?.cooldownPerUser ?? false,
    stockLimit: optionalNumber(item?.stockLimit),
    perStream: optionalNumber(item?.maxPerViewerPerStream),
    sortOrder: Number(item?.sortOrder ?? 0),
  } as const satisfies CatalogForm;
}

// The binding is sent only when it changed, so an older item bound by a pipeline id keeps it untouched.
function targetChange(form: CatalogForm, item: CatalogItem | null) {
  const before = boundTarget(item?.target, item?.pipelineId);

  if (sameTarget(form.target, before))
    return {} as const satisfies CatalogItemChange;

  return { target: targetToWire(form.target) } as const satisfies CatalogItemChange;
}

// An emptied text goes out as '' because the server reads null as "leave it as it is".
export function catalogChange(form: CatalogForm, item: CatalogItem | null) {
  return {
    name: form.name.trim(),
    description: form.description.trim(),
    cost: form.cost,
    iconUrl: form.iconUrl.trim(),
    permission: form.permission,
    cooldownSeconds: form.cooldown,
    cooldownPerUser: form.cooldownPerUser,
    stockLimit: numberOrNull(form.stockLimit),
    maxPerViewerPerStream: numberOrNull(form.perStream),
    sortOrder: form.sortOrder,
    ...targetChange(form, item),
  } as const satisfies CatalogItemChange;
}

// A saved item keeps a limit that is sent as null, so an emptied limit is cleared by name.
export function catalogEdit(form: CatalogForm, item: CatalogItem) {
  return {
    ...catalogChange(form, item),
    clearStockLimit: numberOrNull(form.stockLimit) === null,
    clearMaxPerViewerPerStream: numberOrNull(form.perStream) === null,
  } as const satisfies CatalogItemChange;
}

export function jarForm(jar: SavingsJar | null) {
  return {
    name: jar?.name ?? '',
    description: jar?.description ?? '',
    goal: optionalNumber(jar?.goalAmount),
    iconUrl: jar?.iconUrl ?? '',
    maxWithdrawal: optionalNumber(jar?.maxWithdrawalPerChannel),
  } as const satisfies JarForm;
}

export function jarChange(form: JarForm) {
  return {
    name: form.name.trim(),
    description: form.description.trim(),
    goalAmount: numberOrNull(form.goal),
    iconUrl: form.iconUrl.trim(),
    maxWithdrawalPerChannel: numberOrNull(form.maxWithdrawal),
  } as const satisfies SavingsJarChange;
}

// A saved jar keeps a limit that is sent as null, so an emptied limit is cleared by name.
export function jarEdit(form: JarForm) {
  return {
    ...jarChange(form),
    clearGoalAmount: numberOrNull(form.goal) === null,
    clearMaxWithdrawalPerChannel: numberOrNull(form.maxWithdrawal) === null,
  } as const satisfies SavingsJarChange;
}

export function leaderboardForm(config: LeaderboardConfig | null) {
  return {
    metric: config?.metric ?? 'balance',
    scope: config?.scope ?? 'channel',
    period: config?.period ?? 'alltime',
    topN: Number(config?.topN ?? 10),
    jarId: config?.jarId ?? '',
  } as const satisfies LeaderboardForm;
}

// Who sees the leaderboard is a switch of its own that saves at once, so it is not in the form.
export function leaderboardChange(
  form: LeaderboardForm,
  { id, isPublic }: { id: string | null; isPublic: boolean },
) {
  return {
    id,
    metric: form.metric,
    scope: form.scope,
    period: form.period,
    isPublic,
    topN: form.topN,
    jarId: form.scope === 'jar'
      ? form.jarId
      : null,
  } as const satisfies LeaderboardConfigChange;
}

// Shows a leaderboard to viewers or hides it, and leaves the rest of it as saved.
export function visibilityChange(config: LeaderboardConfig) {
  return leaderboardChange(leaderboardForm(config), { id: config.id, isPublic: !config.isPublic });
}

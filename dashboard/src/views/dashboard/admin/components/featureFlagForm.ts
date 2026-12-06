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

import type { FeatureFlag, SetFeatureFlagRequest } from '@/api/adminFeatureFlags';

export type FlagSort = 'name' | 'rollout';

export type FlagForm = {
  key: string;
  description: string;
  isEnabledGlobally: boolean;
  rolloutPercentage: string;
  minTierKey: string;
  requiresConsent: string;
  deploymentMode: string;
};

export function flagForm(flag: FeatureFlag | null) {
  return {
    key: flag?.key ?? '',
    description: flag?.description ?? '',
    isEnabledGlobally: flag?.isEnabledGlobally ?? false,
    rolloutPercentage: String(flag?.rolloutPercentage ?? 100),
    minTierKey: flag?.minTierKey ?? '',
    requiresConsent: flag?.requiresConsent ?? '',
    deploymentMode: flag?.deploymentMode ?? '',
  } as const satisfies FlagForm;
}

export function isRolloutValid(form: FlagForm): boolean {
  const share = Number(form.rolloutPercentage);

  return String(form.rolloutPercentage).trim() !== '' && share >= 0 && share <= 100;
}

export function flagRequest(form: FlagForm) {
  return {
    key: form.key.trim(),
    description: form.description.trim() || null,
    isEnabledGlobally: form.isEnabledGlobally,
    rolloutPercentage: Number(form.rolloutPercentage),
    minTierKey: form.minTierKey.trim() || null,
    requiresConsent: form.requiresConsent.trim() || null,
    deploymentMode: form.deploymentMode.trim() || null,
  } as const satisfies SetFeatureFlagRequest;
}

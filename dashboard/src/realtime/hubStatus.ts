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

import { computed, ref, type Ref } from 'vue';

// 'refused' is final: the bot does not take this person's sign-in, so the link is not tried again.
export type HubStatus = 'connected' | 'reconnecting' | 'offline' | 'refused';

export const dashboardHubStatus = ref<HubStatus>('offline');
export const adminHubStatus = ref<HubStatus>('offline');

// A channel the server refused to join (no access, unknown class). Cleared when the channel is joined or left.
export type JoinError = { channelId: string; message: string };

export const dashboardJoinErrors = ref<JoinError[]>([]);

// True when the bot refused either live link, so what is on screen no longer follows what happens.
export function useLiveRefused(): Readonly<Ref<boolean>> {
  return computed(() =>
    dashboardHubStatus.value === 'refused' || adminHubStatus.value === 'refused');
}

// The state of the dashboard hub, for the frame. The operator hub has its own status for the admin pages.
export function useHubStatus(): Readonly<Ref<HubStatus>> {
  return dashboardHubStatus;
}

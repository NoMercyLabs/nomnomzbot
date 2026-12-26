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

import { ref } from 'vue';

import type { components } from '@/api/schema';

export type RestoredChannel = components['schemas']['ChannelRestored'];

// What a restore did not bring back: accounts and the paid plan. The frame says so until the person has read it.
export const restoredChannel = ref<RestoredChannel | null>(null);

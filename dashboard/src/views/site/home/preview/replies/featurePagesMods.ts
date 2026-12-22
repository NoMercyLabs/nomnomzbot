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

import { merge } from '@/lib/array';

import { botSettingReplies } from './botSettings';
import { chatConsoleReplies } from './chatConsole';
import { moderationListReplies } from './moderationLists';
import { peopleReplies } from './people';
import { streamSettingReplies } from './streamSettings';

// The sample answers of the features page's chat console, viewer cards and moderation settings pages. Each
// domain keeps its own file beside this one.
export const modPageReplies = merge(
  chatConsoleReplies,
  peopleReplies,
  moderationListReplies,
  streamSettingReplies,
  botSettingReplies,
);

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

import { eventResponseReplies } from './eventResponses';
import { homePageReplies } from './homePage';
import { pollReplies } from './polls';
import { quoteReplies } from './quotes';
import { roleReplies } from './roles';
import { streamInfoReplies } from './streamInfo';
import { timerReplies } from './timers';
import { trustReplies } from './trust';
import { unbanRequestReplies } from './unbanRequests';
import { voiceTriggerReplies } from './voiceTriggers';
import { vtsReplies } from './vts';

// The sample answers of the features page's "go live", "talk with your chat" and "keep your chat safe" pages that
// the home page does not show: stream info, the home page, VTube Studio, thank-yous, timers, quotes, polls, voice
// triggers, the trust policy, unban requests, the events page and the roles.
export const chatPageReplies = merge(
  streamInfoReplies,
  homePageReplies,
  vtsReplies,
  eventResponseReplies,
  timerReplies,
  quoteReplies,
  pollReplies,
  voiceTriggerReplies,
  trustReplies,
  unbanRequestReplies,
  roleReplies,
);

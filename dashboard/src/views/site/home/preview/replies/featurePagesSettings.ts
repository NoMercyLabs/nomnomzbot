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

import { channelManagementReplies } from './channelManagement';
import { customFeedReplies } from './customFeeds';
import { eventJournalReplies } from './eventJournal';
import { featureSwitchReplies } from './featureSwitches';
import { federationReplies } from './federation';
import { guestStarReplies } from './guestStar';
import { pickListReplies } from './pickLists';
import { resourceLimitReplies } from './resourceLimits';
import { webhookReplies } from './webhooks';
import { yourDataReplies } from './yourData';

// The sample answers of the features page's channel settings, connection and data pages. Each domain keeps its
// own file beside this one.
export const settingsPageReplies = merge(
  guestStarReplies,
  webhookReplies,
  customFeedReplies,
  pickListReplies,
  federationReplies,
  yourDataReplies,
  eventJournalReplies,
  channelManagementReplies,
  featureSwitchReplies,
  resourceLimitReplies,
);

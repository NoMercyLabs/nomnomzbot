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

import { automationReplies } from './automation';
import { builtinReplyReplies } from './builtinReplies';
import { discordReplies } from './discord';
import { gameReplies } from './games';
import { giveawayReplies } from './giveaways';
import { mediaShareReplies } from './mediaShare';
import { recapReplies } from './recaps';
import { scriptReplies } from './scripts';
import { soundReplies } from './sounds';
import { supporterReplies } from './supporters';
import { visualEditorReplies } from './visualEditor';

// The sample answers of the features page's reward, sound, build, numbers and connect pages that the home page
// does not show: games, giveaways, media share, sound clips, scripts, stream recaps, API devices, supporters,
// Discord, the catalog and the visual editor. Each domain keeps its own file beside this one.
export const toolPageReplies = merge(
  gameReplies,
  giveawayReplies,
  builtinReplyReplies,
  mediaShareReplies,
  soundReplies,
  scriptReplies,
  recapReplies,
  automationReplies,
  supporterReplies,
  discordReplies,
  visualEditorReplies,
);

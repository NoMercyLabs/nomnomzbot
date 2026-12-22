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

import { blastRadiusReplies } from './blastRadius';
import { chatSettingReplies } from './chatSettings';
import { clickActionReplies } from './clickActions';
import { codeEditorReplies } from './codeEditor';
import { gameConfigReplies } from './gameConfigs';
import { liveOpsReplies } from './liveOps';
import { musicPlaylistReplies } from './musicPlaylists';
import { obsHotkeyReplies } from './obsHotkeys';
import { overlayAudioReplies } from './overlayAudio';
import { randomQuoteReplies } from './randomQuote';
import { setupWizardReplies } from './setupWizard';
import { ttsSettingReplies } from './ttsSettings';
import { youtubeDailyReplies } from './youtubeDaily';

// The answers a visitor reaches only by clicking inside a live example: a second tab, a dialog, a test button,
// the "what does deleting this touch" question. The page's first view never asks for them.
export const clickThroughReplies = merge(
  blastRadiusReplies,
  chatSettingReplies,
  clickActionReplies,
  codeEditorReplies,
  gameConfigReplies,
  liveOpsReplies,
  musicPlaylistReplies,
  obsHotkeyReplies,
  overlayAudioReplies,
  randomQuoteReplies,
  setupWizardReplies,
  ttsSettingReplies,
  youtubeDailyReplies,
);

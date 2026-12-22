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

import type { FakeReply } from '../fakeApi';
import { channelPath, get, one } from './shape';

// The hotkey names OBS itself lists for the studio, the recording and the replay buffer.
const hotkeys = [
  'OBSBasic.StartStreaming',
  'OBSBasic.StopStreaming',
  'OBSBasic.StartRecording',
  'OBSBasic.StopRecording',
  'OBSBasic.PauseRecording',
  'ReplayBuffer.Save',
] as const;

export const obsHotkeyReplies: FakeReply[] = [
  get(`${channelPath}/obs/hotkeys`, one(hotkeys)),
];

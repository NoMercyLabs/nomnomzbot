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
import { channelPath, get, minutesAgo, one } from './shape';

// The events the bot can listen to, in the order of its subscription mask. The first eight are on out of the box;
// the three high-volume ones are opt-in.
const eventNames = [
  'ModelLoadedEvent',
  'TrackingStatusChangedEvent',
  'BackgroundChangedEvent',
  'ModelConfigChangedEvent',
  'HotkeyTriggeredEvent',
  'ModelClickedEvent',
  'ItemEvent',
  'PostProcessingEvent',
  'ModelMovedEvent',
  'ModelOutlineEvent',
  'ModelAnimationEvent',
] as const;

const defaultEventCount = 8;

const connection = {
  mode: 'direct',
  endpoint: 'ws://localhost:8001',
  hasPluginToken: true,
  hasBridgeToken: false,
  eventSubscriptionsMask: (1 << defaultEventCount) - 1,
  isEnabled: true,
  status: 'connected',
  lastConnectedAt: minutesAgo(25),
  eventKinds: eventNames.map((name, index) => ({
    name,
    bit: 1 << index,
    onByDefault: index < defaultEventCount,
  })),
};

// An invented avatar and the hotkeys and expressions that go with it.
const inventory = {
  models: [
    {
      id: 'sample-model-0',
      name: 'Crumb the Cat',
      isLoaded: true,
    },
    {
      id: 'sample-model-1',
      name: 'Toast Goblin',
      isLoaded: false,
    },
    {
      id: 'sample-model-2',
      name: 'Moss Wizard',
      isLoaded: false,
    },
  ],
  hotkeys: [
    {
      id: 'sample-hotkey-0',
      name: 'Wave hello',
      type: 'TriggerAnimation',
    },
    {
      id: 'sample-hotkey-1',
      name: 'Happy eyes',
      type: 'ToggleExpression',
    },
    {
      id: 'sample-hotkey-2',
      name: 'Confetti',
      type: 'ToggleItemScene',
    },
    {
      id: 'sample-hotkey-3',
      name: 'Sleepy',
      type: 'ToggleExpression',
    },
    {
      id: 'sample-hotkey-4',
      name: 'Tail wag',
      type: 'TriggerAnimation',
    },
  ],
  expressions: ['Happy', 'Surprised', 'Sleepy', 'Blush', 'Sparkle eyes'],
  artMeshTags: ['hat', 'glasses', 'tail'],
};

export const vtsReplies: FakeReply[] = [
  get(`${channelPath}/vts/connection`, one(connection)),
  get(`${channelPath}/vts/inventory`, one(inventory)),
];

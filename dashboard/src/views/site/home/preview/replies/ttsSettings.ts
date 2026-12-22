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
// The choices the settings page may offer, and the limits the bot checks a change against.
import options from '../fixtures/tts-options.json';
import { sampleChannel } from '../sampleChannel';
import { channelPath, get, list, one } from './shape';

const tts = `${channelPath}/tts`;

// What a fresh channel starts with: the server's own defaults, which the settings return to on a reset.
const defaults = {
  isEnabled: true,
  mode: 'self_host',
  defaultProvider: 'edge',
  defaultVoiceId: null,
  maxCharacters: 500,
  minPermission: 'everyone',
  skipBotMessages: true,
  readUsernames: true,
  profanityCensorEnabled: true,
  modApprovalRequired: false,
  minBitsToTts: null,
  viewerVoiceSelfServiceEnabled: true,
  hasAzureByokKey: false,
  hasElevenLabsByokKey: false,
  azureRegion: null,
  followsPlatformDefaultVoice: true,
  cooldownSeconds: 0,
} as const;

const lexicon = [
  {
    id: 'sample-lexicon-0',
    phrase: 'brb',
    replacement: 'be right back',
    matchKind: 'word',
    ipa: null,
  },
  {
    id: 'sample-lexicon-1',
    phrase: 'gg',
    replacement: 'good game',
    matchKind: 'word',
    ipa: null,
  },
  {
    id: 'sample-lexicon-2',
    phrase: 'nomz',
    replacement: 'noms',
    matchKind: 'exact',
    ipa: null,
  },
  {
    id: 'sample-lexicon-3',
    phrase: 'toast_goblin',
    replacement: 'toast goblin',
    matchKind: 'exact',
    ipa: null,
  },
] as const;

export const ttsSettingReplies: FakeReply[] = [
  get(`${tts}/config/defaults`, one(defaults)),
  get(`${tts}/config/options`, one(options)),
  get(`${tts}/lexicon`, list(lexicon)),
  get(`${tts}/name-pronunciation`, one({
    channelName: sampleChannel.handle,
    pronunciation: 'crumb tee vee',
  })),
];

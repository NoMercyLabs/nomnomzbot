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

import { sampleColor } from '../sampleChannel';
import type { FakeReply } from '../fakeApi';
import voiceOptions from '../fixtures/options-voice.json';
import { channelPath, get, list, minutesAgo, one } from './shape';

// A new channel's text-to-speech settings: the defaults of the server's TtsConfig entity and TtsConfigOptions.
const config = {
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

// The voices the server lists (the voice option list of a fresh install), read into the voice shape of the page.
// Each item holds its id, its label, and "locale · gender · provider" as its second line.
const voices = voiceOptions.data.items.map((item) => {
  const [locale = '', gender = '', provider = ''] = item.secondaryText.split(' · ');

  return {
    id: item.value,
    name: item.value,
    displayName: item.label,
    locale,
    gender: gender.toLowerCase(),
    provider,
    isDefault: false,
    accent: null,
    age: null,
    styles: [],
    tags: [],
    description: null,
    previewUrl: null,
  };
});

// Invented viewers and lines; the voices are real ones from the list above.
const spoken = [
  {
    by: 'daisy_plays',
    text: 'it compiled on the first try, I do not trust it',
    voice: 0,
  },
  {
    by: 'toast_goblin',
    text: 'the feather is mine now, good luck getting it back',
    voice: 1,
  },
  {
    by: 'nite_owl22',
    text: 'who gave me this voice, I sound like a weather report',
    voice: 2,
  },
  {
    by: 'pixel_moth',
    text: 'first time here, that overlay is amazing',
    voice: 3,
  },
  {
    by: 'late_lurker',
    text: 'hydrate, chat, hydrate',
    voice: 4,
  },
  {
    by: 'mod_kris',
    text: 'reminder that the bug is always in the last file you check',
    voice: 5,
  },
  {
    by: 'daisy_plays',
    text: 'the court finds toast goblin guilty',
    voice: 0,
  },
  {
    by: 'late_lurker',
    text: 'back to lurking, have a good stream',
    voice: 4,
  },
] as const;

const englishVoices = voices.filter((voice) => voice.locale === 'en-US');

const history = spoken.map((line, index) => ({
  id: index + 1,
  text: line.text,
  voiceId: englishVoices[line.voice]?.id ?? '',
  provider: 'edge',
  requestedByUserId: `sample-viewer-${index}`,
  occurredAt: minutesAgo(20 + index * 35),
  requestedByName: line.by,
  requestedByColor: sampleColor(line.by),
  requestedByPlatform: 'twitch',
}));

const tts = `${channelPath}/tts`;

const voicePage = {
  ...list(voices),
  nextPage: null,
};

const historyPage = one({
  items: history,
  nextBefore: null,
});

export const ttsReplies: FakeReply[] = [
  get(`${tts}/config`, one(config)),
  get(`${tts}/voices`, voicePage),
  get(`${tts}/history`, historyPage),
];

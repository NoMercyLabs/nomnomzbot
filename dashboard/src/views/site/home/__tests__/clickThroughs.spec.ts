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

import { describe, expect, it } from 'vitest';

import { merge } from '@/lib/array';

import { answer, type Json, unmatched } from '../preview/fakeApi';

// Every click inside a live feature example asks the sample for one more answer: a second tab, a dialog, a test
// button, "what does deleting this touch". Each one must be a 200 that has the fields its page reads.
const origin = 'https://sample.test';
const channel = '/api/v1/channels/sample-channel';

type Row = { readonly [key: string]: Json };

type Case = {
  name: string;
  method: 'GET' | 'POST';
  path: string;
  fields: readonly string[];
  // The fewest rows a list answer holds; a single record leaves it out.
  rows?: number;
};

const blastFields = ['categories', 'isMinimum', 'totalReferences'] as const;

const reads = [
  {
    name: 'quote of the day',
    method: 'GET',
    path: '/api/v1/quotes/random',
    fields: ['id', 'number', 'text', 'createdAt'],
  },
  {
    name: 'pick lists',
    method: 'GET',
    path: '/api/v1/picklists?Page=1&PageSize=100&Sort=name&Order=asc',
    fields: ['id', 'name'],
    rows: 3,
  },
  {
    name: 'mini-games',
    method: 'GET',
    path: `${channel}/economy/games`,
    fields: ['id', 'gameType', 'category', 'isEnabled', 'requires18Plus', 'permission', 'cooldownSeconds', 'cooldownFloorSeconds'],
    rows: 3,
  },
  {
    name: 'music playlists',
    method: 'GET',
    path: `${channel}/music/playlists?limit=50`,
    fields: ['id', 'name', 'uri', 'trackCount', 'provider'],
    rows: 3,
  },
  {
    name: 'TTS defaults',
    method: 'GET',
    path: `${channel}/tts/config/defaults`,
    fields: ['isEnabled', 'mode', 'defaultProvider', 'maxCharacters', 'minPermission', 'skipBotMessages', 'readUsernames', 'cooldownSeconds'],
  },
  {
    name: 'TTS options',
    method: 'GET',
    path: `${channel}/tts/config/options`,
    fields: ['providers', 'modes', 'minPermissions', 'maxCharactersLimit', 'cooldownSecondsDefault', 'cooldownSecondsMax'],
  },
  {
    name: 'TTS lexicon',
    method: 'GET',
    path: `${channel}/tts/lexicon`,
    fields: ['id', 'phrase', 'replacement', 'matchKind'],
    rows: 3,
  },
  {
    name: 'channel name pronunciation',
    method: 'GET',
    path: `${channel}/tts/name-pronunciation`,
    fields: ['channelName', 'pronunciation'],
  },
  {
    name: 'audio mix',
    method: 'GET',
    path: '/api/v1/audio-mix',
    fields: ['masterVolume', 'ttsVolume', 'musicDuckPercent'],
  },
  {
    name: 'overlay theme color',
    method: 'GET',
    path: '/api/v1/overlay-theme-color',
    fields: ['color'],
  },
  {
    name: 'widget versions',
    method: 'GET',
    path: `${channel}/widgets/01M5H0KHWRF9BB9NWKAWFQ9F26/versions?Page=1&PageSize=25`,
    fields: ['id', 'versionNumber', 'buildStatus', 'createdAt'],
    rows: 3,
  },
  {
    name: 'script pick options',
    method: 'GET',
    path: '/api/v1/pipelines/options/script?PageSize=50',
    fields: ['sourceAvailable', 'items', 'totalCount'],
  },
  {
    name: 'playlist pick options',
    method: 'GET',
    path: '/api/v1/pipelines/options/music_playlist?PageSize=50',
    fields: ['sourceAvailable', 'items', 'totalCount'],
  },
  {
    name: 'script versions',
    method: 'GET',
    path: '/api/v1/code-scripts/sample-script-1/versions?Page=1&PageSize=25',
    fields: ['id', 'codeScriptId', 'version', 'sourceCode', 'compiledHash', 'validationStatus'],
    rows: 3,
  },
  {
    name: 'script project',
    method: 'GET',
    path: '/api/v1/code-scripts/sample-script-1/project',
    fields: ['files', 'manifest'],
  },
  {
    name: 'YouTube daily analytics',
    method: 'GET',
    path: `${channel}/analytics/youtube/daily?from=2025-12-23&to=2026-12-22`,
    fields: ['access', 'days', 'revenueAvailable'],
  },
  {
    name: 'setup wizard',
    method: 'GET',
    path: '/api/v1/system/setup/wizard',
    fields: ['complete', 'steps'],
  },
  {
    name: 'Twitch schedule',
    method: 'GET',
    path: `${channel}/live-ops/schedule`,
    fields: ['segments', 'broadcasterId', 'broadcasterName', 'broadcasterLogin', 'vacation'],
  },
  {
    name: 'raid scoring rules',
    method: 'GET',
    path: `${channel}/live-ops/raids/scoring-rules`,
    fields: ['preferredCategories', 'otherCategoryWeight', 'otherCategoryLabel', 'keywords', 'viewerBands', 'recency', 'balance', 'followedWeight'],
  },
  {
    name: 'clips',
    method: 'GET',
    path: `${channel}/clips`,
    fields: ['clips', 'nextCursor', 'uploadsLeftToday'],
  },
  {
    name: 'chat modes',
    method: 'GET',
    path: `${channel}/chat/settings`,
    fields: ['slowMode', 'slowModeDelay', 'subscriberOnly', 'emotesOnly', 'followersOnly', 'followersOnlyDuration', 'uniqueChatMode', 'nonModeratorChatDelay', 'nonModeratorChatDelayDuration'],
  },
  {
    name: 'raid assessments',
    method: 'GET',
    path: `${channel}/moderation/raid-assessments?Page=1&PageSize=100`,
    fields: ['id', 'raiderTwitchUserId', 'raiderLogin', 'raiderDisplayName', 'viewerCount', 'earlierRaidCount', 'isBanned', 'isNetworkBlocked', 'verdict', 'occurredAt'],
    rows: 3,
  },
  {
    name: 'own name spam removal',
    method: 'GET',
    path: `${channel}/moderation/spam-defense/own-name-removal`,
    fields: ['enabled', 'applies', 'everywhere'],
  },
  {
    name: 'protection status',
    method: 'GET',
    path: `${channel}/moderation/protection-status`,
    fields: ['checks'],
  },
  {
    name: 'lockdown windows',
    method: 'GET',
    path: `${channel}/spam-defense/lockdown`,
    fields: [],
  },
  {
    name: 'chat identity',
    method: 'GET',
    path: `${channel}/chat-identity`,
    fields: ['displayName', 'canManageColor', 'colorScope', 'namedColors', 'badges'],
  },
  {
    name: 'data export',
    method: 'GET',
    path: '/api/v1/gdpr/export',
    fields: ['erasureRequestId', 'exportFormat', 'exportLocation', 'sizeBytes', 'rowsAffected', 'generatedAt', 'document'],
  },
] as const satisfies readonly Case[];

const blastRadius = [
  { name: 'command', path: `${channel}/commands/socials/blast-radius` },
  { name: 'reward', path: `${channel}/rewards/sample-reward-0/blast-radius` },
  { name: 'giveaway', path: '/api/v1/giveaways/sample-giveaway-0/blast-radius' },
  { name: 'sound clip', path: '/api/v1/sound-clips/sample-sound-0/blast-radius' },
  { name: 'Discord server', path: `${channel}/discord/connections/sample-discord-server/blast-radius` },
  { name: 'YouTube integration', path: `${channel}/integrations/youtube/blast-radius` },
  { name: 'OBS integration', path: `${channel}/integrations/obs/blast-radius` },
  { name: 'Discord integration', path: `${channel}/integrations/discord/blast-radius` },
  { name: 'Twitch integration', path: `${channel}/integrations/twitch/blast-radius` },
  { name: 'Spotify integration', path: `${channel}/integrations/spotify/blast-radius` },
  { name: 'widget', path: `${channel}/widgets/sample-widget-3/blast-radius` },
  { name: 'pick list', path: '/api/v1/picklists/sample-picklist-0/blast-radius' },
] as const;

const changes = [
  {
    name: 'event response test',
    method: 'POST',
    path: `${channel}/event-responses/channel.follow/test?live=false`,
    fields: ['eventType', 'variables', 'alerts', 'pipelineSteps', 'chatMessagesSent', 'ttsQueued', 'overlaysShown', 'warnings', 'speechLines'],
  },
  {
    name: 'script test run',
    method: 'POST',
    path: '/api/v1/code-scripts/sample-script-1/test-run',
    fields: ['success', 'durationMs', 'hostCallCount', 'capturedEffects', 'chatOutput', 'log'],
  },
  {
    name: 'integration reconnect',
    method: 'POST',
    path: `${channel}/integrations/spotify/connect`,
    fields: ['authorizeUrl', 'state'],
  },
  {
    name: 'own bot sign-in code',
    method: 'POST',
    path: '/api/v1/auth/twitch/channels/sample-channel/bot/device',
    fields: ['deviceCode', 'userCode', 'verificationUri', 'interval', 'expiresIn'],
  },
  {
    name: 'own bot sign-in check',
    method: 'POST',
    path: '/api/v1/auth/twitch/channels/sample-channel/bot/device/poll',
    fields: ['status'],
  },
] as const satisfies readonly Case[];

const allCases = merge(reads, changes);

async function dataOf(path: string, method: Case['method'] = 'GET'): Promise<Row | Row[]> {
  const reply = answer(method, new URL(path, origin)) ?? new Response(null, { status: 500 });
  const body: { data: Row | Row[] } = await reply.json();

  return body.data;
}

function rowsOf(data: Row | Row[]): Row[] {
  return Array.isArray(data)
    ? data
    : [data];
}

function firstRow(data: Row | Row[]): Row {
  const [first = {}] = rowsOf(data);

  return first;
}

async function statusOf(path: string, method: Case['method'] = 'GET'): Promise<number> {
  const reply = answer(method, new URL(path, origin)) ?? new Response(null, { status: 500 });

  return reply.status;
}

async function missingFields(testCase: Case): Promise<string[]> {
  const rows = rowsOf(await dataOf(testCase.path, testCase.method));

  return testCase.fields.filter((field) => !rows.every((row) => field in row));
}

describe('click-through answers', () => {
  it.each(allCases)('$name answers 200', async (testCase) => {
    expect(await statusOf(testCase.path, testCase.method)).toBe(200);
  });

  it.each(allCases)('$name holds every field its page reads', async (testCase) => {
    expect(await missingFields(testCase)).toEqual([]);
  });

  it.each(reads.filter((testCase) => 'rows' in testCase))(
    '$name lists at least three rows',
    async (testCase) => {
      expect(rowsOf(await dataOf(testCase.path)).length).toBeGreaterThanOrEqual(3);
    },
  );

  it.each(reads.filter((testCase) => 'rows' in testCase))(
    '$name lists at most six rows',
    async (testCase) => {
      expect(rowsOf(await dataOf(testCase.path)).length).toBeLessThanOrEqual(6);
    },
  );

  it('lists the OBS hotkeys as names', async () => {
    const names = await dataOf(`${channel}/obs/hotkeys`);

    expect(names).toContain('OBSBasic.StartRecording');
  });

  it('gives the pick options a value, a label and a state', async () => {
    const options = await dataOf('/api/v1/pipelines/options/script?PageSize=50');
    const items = rowsOf(options).flatMap((row) => row.items as Row[]);
    const missing = items.filter((item) => !('value' in item && 'label' in item && 'state' in item));

    expect(missing).toEqual([]);
  });

  it('names the entry file of the script project', async () => {
    const project = await dataOf('/api/v1/code-scripts/sample-script-1/project');
    const first = firstRow(project);

    expect(Object.keys(first.files as Row)).toContain((first.manifest as Row).entry);
  });

  it('sends the SDK types as plain text', async () => {
    const path = '/api/v1/sdk/types.d.ts?context=widget&widget=01M5H0KHWRF9BB9NWKAWFQ9F26';
    const reply = answer('GET', new URL(path, origin));

    expect(await reply?.text()).toContain('declare');
  });

  it('lets the test run of a script put a line in chat', async () => {
    const result = firstRow(await dataOf('/api/v1/code-scripts/sample-script-1/test-run', 'POST'));

    expect(result.chatOutput).toHaveLength(1);
  });

  it('lets the event response test count the line it sent to chat', async () => {
    const path = `${channel}/event-responses/channel.follow/test?live=false`;
    const result = firstRow(await dataOf(path, 'POST'));

    expect(result.chatMessagesSent).toBe(1);
  });

  it('answers a feature toggle with the feature flipped and keeps it flipped on the next read', async () => {
    const toggle = `${channel}/features/use_ffz/toggle`;
    const flippedRow = firstRow(await dataOf(toggle, 'POST'));
    const listed = rowsOf(await dataOf(`${channel}/features`));
    const afterRead = listed.find((row) => row.featureKey === 'use_ffz');

    await dataOf(toggle, 'POST');

    expect([flippedRow.isEnabled, afterRead?.isEnabled]).toEqual([true, true]);
  });

  describe.each(blastRadius)('blast radius of a $name', ({ path }) => {
    it('answers 200', async () => {
      expect(await statusOf(path)).toBe(200);
    });

    it('holds the totals the dialog reads', async () => {
      const rows = rowsOf(await dataOf(path));

      expect(blastFields.filter((field) => !rows.every((row) => field in row))).toEqual([]);
    });

    it('names each category with a key, a count and a sample', async () => {
      const radius = firstRow(await dataOf(path));
      const categories = radius.categories as Row[];
      const broken = categories.filter((category) =>
        !('categoryKey' in category && 'count' in category && 'sample' in category));

      expect(broken).toEqual([]);
    });
  });

  it('leaves no address without an answer', () => {
    expect(unmatched).toEqual([]);
  });
});

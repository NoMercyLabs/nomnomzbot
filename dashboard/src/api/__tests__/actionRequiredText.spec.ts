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

import { createI18n } from 'vue-i18n';
import { describe, expect, it } from 'vitest';

import en from '@/i18n/locales/en.json';
import { merge } from '@/lib/array';
import nl from '@/i18n/locales/nl.json';
import schemaEn from '@/i18n/schema/en.json';
import schemaNl from '@/i18n/schema/nl.json';

import type { ActionRequiredItem } from '../actionRequired';
import { attentionWords } from '../actionRequiredText';

function translator(locale: 'en' | 'nl') {
  const i18n = createI18n({
    legacy: false,
    locale,
    messages: {
      en: { ...en, ...schemaEn },
      nl: { ...nl, ...schemaNl },
    },
  });

  return {
    t: i18n.global.t,
    te: i18n.global.te,
    locale: i18n.global.locale,
  };
}

function item(overrides: Partial<ActionRequiredItem>): ActionRequiredItem {
  return {
    id: 'a1',
    kind: 'test',
    severity: 'warning',
    titleKey: 'attention_unknown_title',
    messageKey: 'attention_unknown_message',
    parameters: {},
    detectedAt: '2026-10-13T10:00:00Z',
    deepLinkRoute: '',
    sourceUserId: null,
    sourceUserName: null,
    count: 1,
    queueItemIds: [],
    ...overrides,
  };
}

const widgetFailure = item({
  kind: 'owner_action_failed',
  titleKey: 'attention_action_failed_widget_title',
  messageKey: 'attention_action_failed_unknown_message',
  parameters: { action: 'announce', caller: 'Hexagon Backdrop' },
  deepLinkRoute: 'overlays',
});

const callers = [
  'widget',
  'script',
  'script_unnamed',
  'automation',
  'dashboard',
  'raid',
  'timer',
  'reward',
  'event',
  'trigger',
] as const;

const causes = [
  'no_device',
  'player_state',
  'not_connected',
  'unsupported',
  'permission',
  'premium',
  'rate_limited',
  'timeout',
  'unreachable',
  'not_found',
  'settings',
  'overlay_closed',
  'pipeline_only',
  'unknown',
] as const;

const titleKeys = callers.map((caller) => `attention_action_failed_${caller}_title`);
const messageKeys = causes.map((cause) => `attention_action_failed_${cause}_message`);
const actionFailureKeys = Array.from(merge(titleKeys, messageKeys));

describe('attentionWords', () => {
  it('names who ran which action, in the words of the pipeline editor', () => {
    const words = attentionWords(widgetFailure, translator('en'));

    expect(words.title).toBe('Hexagon Backdrop could not run “Announce”');
  });

  it('says an unknown cause is a fault in the bot', () => {
    const words = attentionWords(widgetFailure, translator('en'));

    expect(words.message).toContain('This is a fault in the bot, not something you did.');
  });

  it('says which plan of a deleted channel Stripe did not stop, on the first day too', () => {
    const plan = item({
      titleKey: 'attention_channel_purge_paid_plan_title',
      messageKey: 'attention_channel_purge_paid_plan_message',
      parameters: { plan: 'sub_1' },
    });

    expect(attentionWords(plan, translator('en')).message).toBe(
      'Stripe did not confirm that the plan sub_1 of a deleted channel stopped, so it can charge ' +
      'again. Cancel it in Stripe. The bot tries again every day.',
    );
  });

  it('counts the repeats it folded', () => {
    const words = attentionWords({ ...widgetFailure, count: 3 }, translator('en'));

    expect(words.title).toBe('Hexagon Backdrop could not run “Announce” (3×)');
  });

  it('writes the same item in Dutch', () => {
    const words = attentionWords(widgetFailure, translator('nl'));
    const action = schemaNl.pipelineBlock.announce;

    expect(words.title).toBe(`Hexagon Backdrop kon “${action}” niet uitvoeren`);
  });

  it.each(actionFailureKeys)('has English words for %s', (key) => {
    expect(en.frame.inbox.attention).toHaveProperty(key);
  });

  it.each([
    'attention_filter_action_failed_message',
    'attention_discord_post_failed_message',
    'attention_discord_live_role_failed_message',
    'attention_heat_timeout_failed_message',
    'attention_source_unavailable_message',
  ] as const)('shows no raw error text in %s', (key) => {
    expect(en.frame.inbox.attention[key]).not.toMatch(/\{(error|reason|action)\}/);
  });

  it('says what does not work without the permissions, never their codes', () => {
    const gap = item({
      titleKey: 'attention_permissions_missing_title',
      messageKey: 'attention_permissions_missing_message',
      parameters: {
        scopes: 'channel:manage:polls,channel:manage:redemptions',
        features: 'polls,redemptions,other',
      },
      deepLinkRoute: 'integrations?grant=permissions',
    });

    const words = attentionWords(gap, translator('en'));
    const lost = 'run polls; run and manage channel point rewards; use other bot features';

    expect(words.title).toBe('The bot needs more Twitch permissions');
    expect(words.message).toBe(`Until you give permission, the bot cannot: ${lost}.`);
    expect(words.open).toBe('Give permissions');
    expect(words.route).toBe('/app/settings/integrations?grant=permissions');
  });

  it('picks the one or many title by count and fills the count', () => {
    const held = { titleKey: 'attention_held_title', messageKey: 'attention_held_many_message' };

    const one = attentionWords(item({ ...held, count: 1 }), translator('en'));
    const many = attentionWords(
      item({
        ...held,
        count: 3,
        parameters: { count: '3' },
      }),
      translator('en'),
    );

    expect(one.title).toBe('A chat message is held for review');
    expect(many.title).toBe('3 chat messages are held for review');
    expect(many.message).toBe('AutoMod held 3 messages.');
  });

  it('reads a count the server sent as text', () => {
    const lost = item({ titleKey: 'attention_song_lost_title', count: '2' });

    expect(attentionWords(lost, translator('en')).title).toBe('2 song requests were lost');
  });

  it('names a held message category, or says flagged when the server sent none', () => {
    const base = { titleKey: 'attention_held_title', messageKey: 'attention_held_single_message' };

    const named = item({ ...base, parameters: { category: 'harassment' } });
    const unnamed = item({ ...base, parameters: { category: '' } });

    expect(attentionWords(named, translator('en')).message).toBe(
      'AutoMod held a message (harassment).',
    );

    expect(attentionWords(unnamed, translator('en')).message).toBe(
      'AutoMod held a message (flagged).',
    );
  });

  it('uses the no-detail words when Twitch gave no reason for a shared ban', () => {
    const failed = {
      messageKey: 'attention_shared_ban_twitch_ban_failed_message',
      parameters: {
        count: '4',
        targetName: 'badguy',
        detail: '',
      },
    };

    const withDetail = item({
      ...failed,
      parameters: { ...failed.parameters, detail: 'rate limit' },
    });
    const without = item(failed);

    expect(attentionWords(withDetail, translator('en')).message).toContain(
      'for badguy: rate limit.',
    );

    expect(attentionWords(without, translator('en')).message).toContain(
      'for badguy. They are not banned',
    );
  });

  // The ban uses the channel owner's sign-in, so the bot being a moderator changes nothing.
  it.each([
    'rate limit',
    '',
  ])('never blames the bot moderator for a failed shared ban (detail "%s")', (detail) => {
    const failed = item({
      messageKey: 'attention_shared_ban_twitch_ban_failed_message',
      parameters: {
        count: '4',
        targetName: 'badguy',
        detail,
      },
    });

    const english = attentionWords(failed, translator('en')).message;

    expect(english).toContain('sign in with Twitch again');
    expect(english).not.toContain('bot is a moderator');
    expect(attentionWords(failed, translator('nl')).message).not.toContain('bot moderator is');
  });

  it('writes the provider and source names the way a reader says them', () => {
    const reauth = item({
      titleKey: 'attention_integration_reauth_title',
      parameters: { provider: 'youtube' },
    });
    const source = item({
      titleKey: 'attention_source_unavailable_title',
      parameters: { source: 'unban_requests' },
    });
    const other = item({
      titleKey: 'attention_source_unavailable_title',
      parameters: { source: 'whatever' },
    });

    expect(attentionWords(reauth, translator('en')).title).toBe('YouTube: sign in again');
    expect(attentionWords(source, translator('en')).title).toBe('Could not check unban requests');

    expect(attentionWords(other, translator('en')).title).toBe(
      'Could not check one of your checks',
    );
  });

  it('writes the Spotify pause as a clock time, with the date when it is another day', () => {
    const now = new Date(2026, 9, 13, 20, 0);
    const sameDay = new Date(2026, 9, 13, 22, 47);
    const nextDay = new Date(2026, 9, 14, 1, 5);
    const spotify = (until: Date) =>
      item({
        titleKey: 'attention_spotify_blocked_title',
        parameters: { until: until.toISOString() },
      });

    expect(attentionWords(spotify(sameDay), translator('en'), now).title).toMatch(
      /^Spotify paused your music until 10:47\sPM$/,
    );

    expect(attentionWords(spotify(nextDay), translator('en'), now).title).toMatch(
      /^Spotify paused your music until Oct\u00A014, 1:05\sAM$/,
    );

    expect(attentionWords(spotify(nextDay), translator('nl'), now).title).toContain('14\u00A0okt');
  });

  it('tells the streamer to lift the ban first and make the bot a moderator after that', () => {
    const banned = item({
      kind: 'bot_banned',
      titleKey: 'attention_bot_banned_title',
      messageKey: 'attention_bot_banned_message',
      parameters: { botName: 'some_bot' },
      deepLinkRoute: 'people/overview',
    });

    const english = attentionWords(banned, translator('en'));
    const dutch = attentionWords(banned, translator('nl'));

    expect(english.title).toBe('some_bot is banned in your channel');
    expect(english.message).toMatch(/\/unban some_bot.*\/mod some_bot/);
    expect(dutch.title).toBe('some_bot is verbannen in je kanaal');
    expect(dutch.message).toMatch(/\/unban some_bot.*\/mod some_bot/);
  });

  it('shows the plain fallback title and no message for a key it has no words for', () => {
    const words = attentionWords(item({ titleKey: 'attention_brand_new_title' }), translator('en'));

    expect(words.title).toBe('Something needs your attention');
    expect(words.message).toBeNull();
  });

  it('leaves a missing parameter empty, as the app does', () => {
    const report = item({ titleKey: 'attention_report_title', parameters: {} });

    expect(attentionWords(report, translator('en')).title).toBe(' was reported by a viewer');
  });
});

function routeOf(deepLinkRoute: string) {
  return attentionWords(item({ deepLinkRoute }), translator('en')).route;
}

describe('attention route', () => {
  it.each([
    ['home', '/app'],
    ['overlays', '/app/overlays'],
    ['overlays?id=abc', '/app/overlays?id=abc'],
    ['scripts?script=abc', '/app/scripts?script=abc'],
    ['people/overview', '/app/people'],
    ['people/roles', '/app/settings/permissions'],
    ['reports', '/app/settings/reports'],
    ['unban-requests', '/app/settings/unban-requests'],
    ['/tts', '/app/tts'],
    ['music/song-requests', '/app/music'],
    ['integrations', '/app/settings/integrations'],
    ['webhooks', '/app/settings/webhooks'],
    ['discord', '/app/settings/discord'],
    ['api-devices', '/app/settings/api-devices'],
    ['channel-points', '/app/channel-points'],
    ['triggers-timers/timers', '/app/triggers-timers?view=timers'],
    ['event-responses/responses', '/app/event-responses'],
  ])('sends the server route %j to the Vue page %j', (deepLinkRoute, route) => {
    expect(routeOf(deepLinkRoute)).toBe(route);
  });

  it('shows no button when the server names no page', () => {
    expect(routeOf('')).toBeNull();
  });
});

describe('attention words files', () => {
  it('has the same keys in English and Dutch', () => {
    const english = Object.keys(en.frame.inbox.attention).sort();
    const dutch = Object.keys(nl.frame.inbox.attention).sort();

    expect(dutch).toEqual(english);
  });

  it('has the same placeholders in English and Dutch for every key', () => {
    const names = (text = '') => [...text.matchAll(/\{(\w+)\}/g)].map((hit) => hit[1]).sort();
    const english: Record<string, string> = en.frame.inbox.attention;
    const dutch: Record<string, string> = nl.frame.inbox.attention;

    const placeholders = (words: Record<string, string>) =>
      Object.fromEntries(Object.keys(english).map((key) => [key, names(words[key])]));

    expect(placeholders(dutch)).toEqual(placeholders(english));
  });
});

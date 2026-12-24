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

import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

import { VueQueryPlugin } from '@tanstack/vue-query';
import { mount } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { describe, expect, it, vi } from 'vitest';

import type { ChatLine } from '@/api/chat';
import type { components } from '@/api/schema';
import { i18n } from '@/i18n';
import appWords from '@/i18n/locales/en.json';
import type { CommandOutcome } from '@/realtime/payloads';
import { activityLine } from '@/realtime/redemptionLines';

import { chatDisplayDefaults, type ChatDisplay } from '../chatDisplay';
import {
  hidesBotReply,
  withCommandLines,
} from '../commandLines';
import ChatLineView from '../components/ChatLine.vue';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: { value: true }, can: (action: string): boolean => action === 'chat:send' }),
}));

// The file where the bot words each refusal; the chat needs its own words for the same codes.
const repliesFile = '../server/src/NomNomzBot.Infrastructure/Music/SongRequestRefusalReplies.cs';
const refusalReplies = readFileSync(resolve(repliesFile), 'utf8');

i18n.global.mergeLocaleMessage('en', appWords);
i18n.global.mergeLocaleMessage('en', en);

const display = { ...chatDisplayDefaults } as const satisfies ChatDisplay;

const base = activityLine({
  broadcasterId: 'c1',
  redemptionId: 'r1',
  userId: 'u1',
  userLogin: 'moeh',
  userDisplayName: 'Moeh',
  userInput: null,
  timestamp: '2026-12-22T20:00:00Z',
} as Parameters<typeof activityLine>[0]);

const typedText = (text: string): ChatLine['fragments'][number] => ({
  type: 'text',
  text,
  emote: null,
  cheermote: null,
  mention: null,
  linkPreview: null,
});

function line(overrides: Partial<ChatLine>) {
  return {
    ...base,
    redemption: undefined,
    ...overrides,
  } as const satisfies ChatLine;
}

const track = {
  queued: true,
  refusalCode: null,
  title: 'Tune',
  artist: 'Artist',
  provider: 'spotify',
  position: 3,
  url: 'https://open.spotify.com/track/abc',
  imageUrl: 'https://i.scdn.co/image/abc',
} as const satisfies components['schemas']['SongRequestOutcome'];

const queued: CommandOutcome = {
  commandName: 'sr',
  arguments: 'tune',
  succeeded: true,
  effects: ['song_request'],
  failure: null,
  pipelineName: null,
  songRequest: track,
};

const refused: CommandOutcome = {
  ...queued,
  succeeded: false,
  songRequest: {
    ...track,
    queued: false,
    refusalCode: 'NOT_FOUND',
    title: null,
  },
};

const ask = line({
  id: 'ask',
  message: '!sr tune',
  isCommand: true,
});
const need = line({
  id: 'need',
  message: 'Queued',
  botReplyKind: 'need_to_know',
  answersMessageId: 'ask',
});
const fun = line({
  id: 'fun',
  message: 'Nice!',
  botReplyKind: 'fun',
  answersMessageId: 'ask',
});

describe('command lines in the feed', () => {
  it('turns a command message into a command line holding the live outcome', () => {
    const [shown] = withCommandLines([ask], display, { ask: queued });

    expect(shown?.command?.outcome).toEqual(queued);
  });

  it('bundles the bot replies into the command line and drops them as own lines', () => {
    const shown = withCommandLines([ask, need, fun], display, {});

    expect(shown.map((item) => item.id)).toEqual(['ask']);
    expect(shown[0]?.command?.replies.map((reply) => reply.id)).toEqual(['need', 'fun']);
  });

  it('keeps replies as their own lines when bundling is off', () => {
    const shown = withCommandLines([ask, need], { ...display, bundleReplies: false }, {});

    expect(shown.map((item) => item.id)).toEqual(['ask', 'need']);
  });

  it('hides fun replies without hiding need-to-know ones', () => {
    const shown = withCommandLines([need, fun], { ...display, funReplies: false }, {});

    expect(shown.map((item) => item.id)).toEqual(['need']);
  });

  // A raid call-out or a timer line answers nobody: the reply switches never take it away.
  it('keeps a bot line that answers no command while both reply switches are off', () => {
    const raid = line({
      id: 'raid',
      message: 'Raid! PogChamp',
      botReplyKind: 'need_to_know',
      answersMessageId: null,
    });

    const off = {
      ...display,
      needToKnowReplies: false,
      funReplies: false,
    };
    const shown = withCommandLines([ask, need, fun, raid], off, {});

    expect(shown.map((item) => item.id)).toEqual(['ask', 'raid']);
  });

  // Stoney, 2026-12-24: "music requests are not need to know". A song paid with channel points has no
  // command message, so its line answers nobody.
  it('hides a fun line that answers no command while fun replies are off', () => {
    const song = line({
      id: 'song',
      message: 'Song queued: Daft Punk - One More Time',
      botReplyKind: 'fun',
      answersMessageId: null,
    });

    const shown = withCommandLines([ask, need, song], { ...display, funReplies: false }, {});

    expect(shown.map((item) => item.id)).toEqual(['ask']);
    expect(hidesBotReply(song, display)).toBe(false);
  });

  // Stoney, 2026-12-24: "if i turn off commands i don't want to see them at all".
  it('leaves nothing of a command while commands are off, whatever the other switches say', () => {
    const chatter = line({ id: 'hi', message: 'hi' });
    const off = { ...display, commands: false };

    for (const commandLines of [true, false]) {
      for (const bundleReplies of [true, false]) {
        const shown = withCommandLines(
          [ask, need, fun, chatter],
          {
            ...off,
            commandLines,
            bundleReplies,
          },
          { ask: queued },
        );

        expect(shown.map((item) => item.id)).toEqual(['hi']);
      }
    }
  });

  // Stoney, 2026-12-24: "music requests are not need to know".
  it('takes the song of a request away with the fun and music replies', () => {
    const shown = withCommandLines([ask], { ...display, funReplies: false }, { ask: queued });

    expect(shown.map((item) => item.id)).toEqual(['ask']);
    expect(shown[0]?.command?.outcome).toBeNull();
  });

  it('reads exactly as before with command lines off', () => {
    const off = { ...display, commandLines: false };
    const shown = withCommandLines([ask, need], off, { ask: queued });

    expect(shown).toEqual([ask, need]);
  });
});

describe('a command is a normal message with its outcome added', () => {
  interface Shown {
    display?: Partial<ChatDisplay>;
    line?: Partial<ChatLine>;
    viewer?: boolean;
  }

  function drawn(message: string, outcome: CommandOutcome | null, shown: Shown = {}) {
    const typed = {
      ...ask,
      message,
      fragments: [typedText(message)],
      command: { outcome, replies: [need] },
      ...shown.line,
    } as const satisfies ChatLine;

    return mount(ChatLineView, {
      props: {
        line: typed,
        channelId: 'c1',
        display: { ...display, ...shown.display },
        index: 0,
        me: null,
        viewer: shown.viewer,
      },
      global: {
        plugins: [i18n, createPinia(), VueQueryPlugin],
        stubs: { UserName: true },
      },
    });
  }

  type Drawn = ReturnType<typeof drawn>;

  const words = (shown: Drawn): string =>
    shown.get('p').text().replace(/\s+/g, ' ');

  const soundPlayed: CommandOutcome = {
    ...queued,
    effects: ['sound'],
    songRequest: null,
  };

  // Stoney 2026-12-24: "i don't like this, it needs to be a normal message shape with the extra decoration".
  it('keeps the picture, the name color and the edge of a message, with no header above it', () => {
    const shown = drawn('!sr tune', queued, {
      display: {
        avatars: true,
        rows: 'two',
        nameColors: 'sent',
      },
      line: { avatarUrl: 'https://cdn.test/moeh.png', color: '#00ff00' },
    });

    expect(shown.get('[data-avatar]').attributes('src')).toBe('https://cdn.test/moeh.png');
    expect(shown.get('user-name-stub').attributes('style')).toBe('color: rgb(0, 255, 0);');
    expect(shown.find('[data-line-header]').exists()).toBe(false);
  });

  it('says what was typed and how it went', () => {
    expect([queued, refused, soundPlayed].map((outcome) => words(drawn('!sr tune', outcome)))).toEqual([
      '!sr tune',
      '!sr tune No track was found',
      '!sr tune Played a sound',
    ]);
  });

  it('shows the queued track and its place', () => {
    const text = drawn('!sr tune', queued).get('[data-command-track]').text();

    expect(text).toContain('Tune');
    expect(text).toContain('Artist');
    expect(text).toContain('Place 3 in the queue');
  });

  it('shows the queued track with its cover instead of the link the viewer typed', () => {
    const shown = drawn('!sr https://open.spotify.com/track/abc?si=x please', queued);

    expect(shown.get('[data-command-track] img').attributes('src')).toBe(track.imageUrl);
    expect(words(shown)).toBe('!sr');
  });

  it('keeps the typed link when no song was found for it', () => {
    const shown = drawn('!sr https://open.spotify.com/track/abc', refused);

    expect(words(shown)).toContain('https://open.spotify.com/track/abc');
    expect(shown.find('[data-command-track]').exists()).toBe(false);
  });

  // Stoney 2026-12-24: "why is the request not parsed as a youtube og embed like spotify?"
  it('shows the song of a refused request with its cover and the reason, and no place in the queue', () => {
    const song = {
      ...track,
      queued: false,
      refusalCode: 'TRACK_NOT_MUSIC',
      provider: 'youtube',
      position: null,
    };
    const shown = drawn('!sr https://www.youtube.com/watch?v=u0aAMvvw_co', { ...refused, songRequest: song });
    const card = shown.get('[data-command-track]');

    expect(card.get('img').attributes('src')).toBe(track.imageUrl);
    expect(card.text()).toMatch(/Tune.*Artist.*YouTube/s);
    expect(card.text()).not.toContain('queue');
    expect(shown.get('[data-command-refusal]').text()).toBe(en.dashboard.chat.command.refusal.TRACK_NOT_MUSIC);
    expect(words(shown)).not.toContain('https://');
  });

  // Stoney 2026-12-24: "also brand them youtuve or spotify please".
  it('says which service the song comes from, as a card and as words', () => {
    for (const [provider, name] of [['spotify', 'Spotify'], ['youtube', 'YouTube']] as const) {
      for (const linkPreviews of [true, false]) {
        const outcome = { ...queued, songRequest: { ...track, provider } };
        const shown = drawn('!sr tune', outcome, { display: { linkPreviews } });

        expect(shown.find('[data-song-brand]').exists()).toBe(true);
        expect(shown.get('[data-command-track]').text()).toContain(name);
      }
    }
  });

  it('keeps the cover in the card on a line without a left column', () => {
    const coverOf = (shown: Partial<ChatDisplay>) =>
      drawn('!sr tune', queued, { display: shown }).get('[data-link-preview-image]').classes();

    expect(coverOf({ rows: 'one', timestamps: 'off' })).not.toContain('absolute');
    expect(coverOf({ rows: 'two', avatars: false })).not.toContain('absolute');
    expect(coverOf({ rows: 'one', timestamps: '24' })).toContain('absolute');
    expect(coverOf({ rows: 'two', avatars: true })).toContain('absolute');
  });

  it('says a queued song without a known place is in the queue', () => {
    const shown = drawn('!sr tune', { ...queued, songRequest: { ...track, position: null } });

    expect(shown.get('[data-command-track]').text()).toContain('Artist · In the queue');
  });

  it('keeps the command as it was typed once the outcome arrives', () => {
    expect(drawn('!sr tune', null).get('[data-command-name]').text()).toBe('!sr');
    expect(drawn('!sr tune', queued).get('[data-command-name]').text()).toBe('!sr');
  });

  it('names the command and keeps every word when the message does not hold its name', () => {
    const shown = drawn('hello all', { ...soundPlayed, commandName: 'greet' });

    expect(words(shown)).toBe('greet hello all Played a sound');
  });

  it('shows the track as words with link cards off, and for a run stored before it had a link', () => {
    const old = {
      ...track,
      url: null,
      imageUrl: null,
    };
    const lines = [
      drawn('!sr tune', queued, { display: { linkPreviews: false } }),
      drawn('!sr tune', { ...queued, songRequest: old }),
    ];

    for (const shown of lines) {
      expect(shown.find('[data-command-track] button').exists()).toBe(false);
      expect(shown.get('[data-command-track]').text()).toContain('Tune · Artist · Place 3 in the queue');
    }
  });

  it('draws the bundled reply inside the line, unless a song outcome already says the same', () => {
    expect(drawn('!sr tune', null).get('[data-command-reply]').text()).toContain('Queued');
    expect(drawn('!sr tune', queued).find('[data-command-reply]').exists()).toBe(false);
    expect(drawn('!sr tune', refused).find('[data-command-reply]').exists()).toBe(false);
  });

  it('tells a need-to-know reply from a fun one by weight and by words for screen readers', () => {
    const command = { outcome: soundPlayed, replies: [need, fun] };
    const replies = drawn('!sr tune', soundPlayed, { line: { command } }).findAll('[data-command-reply]');

    expect(replies.map((reply) => reply.classes('text-muted-foreground'))).toEqual([false, true]);

    expect(replies.map((reply) => reply.get('.sr-only').text())).toEqual([
      'Bot reply, need to know',
      'Bot reply, fun',
    ]);
  });

  // Stoney 2026-12-24, on a refused YouTube link: "i can not act on this with a reply command".
  it('offers a reply on a refused request', async () => {
    const shown = drawn('!sr https://www.youtube.com/watch?v=u0aAMvvw_co', refused);

    await shown.get('[data-line-action="reply"]').trigger('click');

    expect(shown.emitted('reply')).toHaveLength(1);
  });

  it('has words for every reason the bot can refuse a song', () => {
    const codes = [...refusalReplies.matchAll(/"([A-Z][A-Z_]+)" =>/g)].map((match) => match[1] ?? '');
    const missing = [en, nl].map((locale) =>
      codes.filter((code) => !(code in locale.dashboard.chat.command.refusal)));

    expect(codes.length).toBeGreaterThan(25);
    expect(missing).toEqual([[], []]);
  });

  it('marks a refused request and not a queued one', () => {
    expect(drawn('!sr tune', refused).attributes('data-command-refused')).toBe('true');
    expect(drawn('!sr tune', queued).attributes('data-command-refused')).toBeUndefined();
  });

  it('shows the setup that broke behind a command to a moderator, and never to a viewer', () => {
    const broken: CommandOutcome = {
      ...queued,
      succeeded: false,
      effects: ['pipeline'],
      failure: 'error',
      pipelineName: 'Raid flow',
      songRequest: null,
    };
    const viewer = drawn('!sr tune', broken, { viewer: true });

    expect(drawn('!sr tune', broken).get('[data-command-refusal]').text()).toBe('The command failed');
    expect(viewer.text()).not.toContain('Raid flow');
    expect(viewer.attributes('data-command-refused')).toBeUndefined();
  });
});

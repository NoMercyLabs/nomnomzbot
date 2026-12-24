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

import { mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';

import type { ChatLine } from '@/api/chat';
import type { components } from '@/api/schema';
import { i18n } from '@/i18n';
import appWords from '@/i18n/locales/en.json';
import type { CommandOutcome } from '@/realtime/payloads';
import { activityLine } from '@/realtime/redemptionLines';

import { chatDisplayDefaults, type ChatDisplay } from '../chatDisplay';
import { withCommandLines } from '../commandLines';
import CommandLine from '../components/CommandLine.vue';
import en from '../i18n/en.json';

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

  it('reads exactly as before with command lines off', () => {
    const off = { ...display, commandLines: false };
    const shown = withCommandLines([ask, need], off, { ask: queued });

    expect(shown).toEqual([ask, need]);
  });
});

describe('a command line', () => {
  function drawn(outcome: CommandOutcome | null) {
    return mount(CommandLine, {
      props: { line: { ...ask, command: { outcome, replies: [need] } }, display },
      global: { plugins: [i18n], stubs: { UserName: true } },
    });
  }

  it('shows the queued track and its place', () => {
    const text = drawn(queued).get('[data-command-track]').text();

    expect(text).toContain('Tune');
    expect(text).toContain('Artist');
    expect(text).toContain('Place 3 in the queue');
  });

  function asked(words: string, songRequest: CommandOutcome['songRequest'], shown: ChatDisplay = display) {
    const outcome = {
      ...queued,
      arguments: words,
      songRequest,
    };

    return mount(CommandLine, {
      props: { line: { ...ask, command: { outcome, replies: [] } }, display: shown },
      global: { plugins: [i18n], stubs: { UserName: true } },
    });
  }

  it('shows the queued track as a card with its cover instead of the link the viewer typed', () => {
    const line = asked('https://open.spotify.com/track/abc?si=x please', track);

    expect(line.get('[data-command-track] img').attributes('src')).toBe(track.imageUrl);
    expect(line.find('[data-command-arguments]').exists()).toBe(false);
    expect(line.text()).not.toContain('https://');
  });

  // Stoney 2026-12-24: "also brand them youtuve or spotify please".
  it('says which service the song comes from, as a card and as words', () => {
    for (const [provider, name] of [['spotify', 'Spotify'], ['youtube', 'YouTube']] as const) {
      for (const linkPreviews of [true, false]) {
        const line = asked('tune', { ...track, provider }, { ...display, linkPreviews });

        expect(line.find('[data-song-brand]').exists()).toBe(true);
        expect(line.get('[data-command-track]').text()).toContain(name);
      }
    }
  });

  it('keeps the cover in the card on a line without a left column', () => {
    const bare = asked('tune', track, {
      ...display,
      rows: 'one',
      timestamps: 'off',
    });
    const timed = asked('tune', track, {
      ...display,
      rows: 'one',
      timestamps: '24',
    });

    expect(bare.get('[data-link-preview-image]').classes()).not.toContain('absolute');
    expect(timed.get('[data-link-preview-image]').classes()).toContain('absolute');
  });

  // Stoney 2026-12-24: "it's not using the users color".
  it('draws the name in the color of the person, or in none with name colors off', () => {
    const colorOf = (shown: ChatDisplay) =>
      mount(CommandLine, {
        props: { line: { ...ask, color: '#00ff00' }, display: shown },
        global: { plugins: [i18n], stubs: { UserName: true } },
      }).get('user-name-stub').attributes('style');

    expect(colorOf({ ...display, nameColors: 'sent' })).toBe('color: rgb(0, 255, 0);');
    expect(colorOf({ ...display, nameColors: 'off' })).toBeUndefined();
  });

  it('says a queued song without a known place is in the queue', () => {
    const line = asked('tune', { ...track, position: null });

    expect(line.get('[data-command-track]').text()).toContain('Artist · In the queue');
  });

  it('keeps the command as it was typed once the outcome arrives', () => {
    expect(drawn(null).get('[data-command-name]').text()).toBe('!sr');
    expect(drawn(queued).get('[data-command-name]').text()).toBe('!sr');
  });

  it('names the command when the message that ran it does not hold its name', () => {
    const line = drawn({ ...queued, commandName: 'greet' });

    expect(line.get('[data-command-name]').text()).toBe('greet');
  });

  it('keeps the typed link when the request was refused', () => {
    const line = asked('https://open.spotify.com/track/abc', refused.songRequest);

    expect(line.get('[data-command-arguments]').text()).toBe('https://open.spotify.com/track/abc');
  });

  it('shows the track as words with link cards off, and for a run stored before it had a link', () => {
    const off = asked('tune', track, { ...display, linkPreviews: false });
    const old = asked('tune', {
      ...track,
      url: null,
      imageUrl: null,
    });

    for (const line of [off, old]) {
      expect(line.find('[data-command-track] button').exists()).toBe(false);
      expect(line.get('[data-command-track]').text()).toContain('Tune · Artist · Place 3 in the queue');
    }
  });

  it('shows the refusal reason in plain words', () => {
    expect(drawn(refused).get('[data-command-refusal]').text()).toBe('No track was found');
  });

  it('draws the bundled reply inside the line', () => {
    expect(drawn(null).get('[data-command-reply]').text()).toContain('Queued');
  });

  it('draws no bot reply under a song outcome that already says the same', () => {
    expect(drawn(queued).find('[data-command-reply]').exists()).toBe(false);
    expect(drawn(refused).find('[data-command-reply]').exists()).toBe(false);
  });

  const setup: CommandOutcome = {
    ...queued,
    succeeded: false,
    effects: ['pipeline'],
    failure: 'error',
    pipelineName: 'Raid flow',
    songRequest: null,
  };

  function drawnFor(viewer: boolean) {
    return mount(CommandLine, {
      props: {
        line: { ...ask, command: { outcome: setup, replies: [] } },
        display,
        viewer,
      },
      global: { plugins: [i18n], stubs: { UserName: true } },
    });
  }

  it('shows a moderator the failure behind a command', () => {
    expect(drawnFor(false).get('[data-command-refusal]').text()).toBe('The command failed');
  });

  it('shows a viewer neither the failure nor the pipeline name', () => {
    expect(drawnFor(true).text()).not.toContain('Raid flow');
    expect(drawnFor(true).find('[data-command-refusal]').exists()).toBe(false);
  });
});

describe('a command line is a normal line with a highlight', () => {
  function framed(outcome: CommandOutcome | null, replies: ChatLine[]) {
    return mount(CommandLine, {
      props: { line: { ...ask, command: { outcome, replies } }, display },
      global: { plugins: [i18n], stubs: { UserName: true } },
    });
  }

  const soundPlayed: CommandOutcome = {
    ...queued,
    effects: ['sound'],
    songRequest: null,
  };

  it('draws through the shared frame', () => {
    expect(framed(queued, []).find('[data-line-frame]').exists()).toBe(true);
  });

  // Stoney 2026-12-24: "its adding a new line with the username and command when it can be placed in one line".
  it('says who, what and how it went in one row, with no header row above it', () => {
    const rows = [queued, refused, soundPlayed].map((outcome) =>
      framed(outcome, []));

    expect(rows.map((row) => row.find('[data-line-header]').exists())).toEqual([false, false, false]);

    expect(rows.map((row) => row.get('[data-command-head]').text().replace(/\s+/g, ' '))).toEqual([
      '!sr',
      '!sr tune No track was found',
      '!sr tune Played a sound',
    ]);
  });

  it('keeps the time in the one row of a two-row chat', () => {
    const line = mount(CommandLine, {
      props: {
        line: { ...ask, command: { outcome: null, replies: [] } },
        display: {
          ...display,
          rows: 'two',
          timestamps: '24',
        },
      },
      global: { plugins: [i18n], stubs: { UserName: true } },
    });

    expect(line.get('[data-command-head]').findAll('time')).toHaveLength(1);
    expect(line.findAll('time')).toHaveLength(1);
  });

  it('takes the warning tone for a refused request and stays neutral for a queued one', () => {
    expect(framed(refused, []).get('[data-line-frame]').attributes('data-tone')).toBe('warning');
    expect(framed(queued, []).get('[data-line-frame]').attributes('data-tone')).toBe('neutral');
  });

  it('tells a need-to-know reply from a fun one by weight and by words for screen readers', () => {
    const replies = framed(soundPlayed, [need, fun]).findAll('[data-command-reply]');

    expect(replies.map((reply) => reply.classes('text-muted-foreground'))).toEqual([false, true]);

    expect(replies.map((reply) => reply.get('.sr-only').text())).toEqual([
      'Bot reply, need to know',
      'Bot reply, fun',
    ]);
  });
});

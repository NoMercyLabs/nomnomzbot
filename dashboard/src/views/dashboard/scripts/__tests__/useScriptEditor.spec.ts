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

import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { mount } from '@vue/test-utils';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent } from 'vue';

import type { TestRunRequest } from '@/composables/useEditorBridge';
import { i18n } from '@/i18n';

import { useScriptEditor } from '../components/useScriptEditor';
import en from '../i18n/en.json';

type Posted = {
  path: string;
  id: string;
  body: Record<string, unknown>;
};
type PostOptions = { params: { path: { id: string } }; body: Record<string, unknown> };

const state = vi.hoisted(() => ({
  posted: [] as Posted[],
  status: 200,
  saveRefused: false,
  rebuilt: [
    // A user that built has no `error` at all: the server leaves an empty field out.
    {
      id: 'w1',
      name: 'Banner',
      kind: 'widget',
    },
    {
      id: 's1',
      name: 'Welcome',
      kind: 'script',
      error: 'No matching export "greet".',
    },
  ],
}));

const BROKEN = 'Welcome does not work with the new code, so it keeps the old code: No matching export "greet".';

const PROJECT = {
  files: { 'index.ts': 'bot.send("saved");' },
  manifest: {
    entry: 'index.ts',
    kind: 'script',
    framework: 'none',
  },
};

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => {
      if (path.endsWith('/project'))
        return { data: { data: PROJECT }, response: { status: 200, ok: true } };

      if (path.endsWith('/sdk/types.d.ts'))
        return { data: 'declare const bot: unknown;', response: { status: 200, ok: true } };

      return { data: { data: [], hasMore: false }, response: { status: 200, ok: true } };
    },
    PUT: async () =>
      state.saveRefused
        ? {
            error: {
              message: 'The script does not compile.',
              data: { errors: [{
                message: 'Cannot find name nope.',
                file: 'index.ts',
                line: 1,
              }] },
            },
            response: {
              status: 400,
              ok: false,
              statusText: '',
            },
          }
        : {
            data: { data: { rebuilt: state.rebuilt } },
            response: {
              status: 200,
              ok: true,
              statusText: '',
            },
          },
    POST: async (path: string, options: PostOptions) => {
      if (path.endsWith('/publish'))
        return { data: { data: { rebuilt: state.rebuilt } }, response: { status: 200, ok: true } };

      state.posted.push({
        path,
        id: options.params.path.id,
        body: options.body,
      });

      if (state.status === 400)
        return {
          error: {
            message: 'The script does not compile.',
            code: 'COMPILE_FAILED',
            data: {
              errors: [{
                code: 'TS2304',
                message: 'Cannot find name nope.',
                file: 'lib/util.ts',
                line: 4,
                column: 9,
              }],
            },
          },
          response: {
            status: 400,
            ok: false,
            headers: new Headers(),
          },
        };

      if (state.status === 429)
        return {
          error: { message: 'Slow down' },
          response: {
            status: 429,
            ok: false,
            headers: new Headers({ 'Retry-After': '30' }),
          },
        };

      return {
        data: {
          data: {
            success: false,
            durationMs: '12',
            hostCallCount: '1',
            error: 'boom',
            errorPosition: {
              file: 'index.ts',
              line: '3',
              column: '7',
            },
            capturedEffects: [{ name: 'chat.send', argsPreview: '"hi"' }],
            chatOutput: ['hi'],
            log: [],
            variablesSet: { lastRoll: '4' },
            console: ['log line'],
            timeline: [{
              seq: '1',
              kind: 'Console',
              text: 'log line',
            }],
          },
        },
        response: {
          status: 200,
          ok: true,
          headers: new Headers(),
        },
      };
    },
  },
}));

async function openEditor() {
  let editor!: ReturnType<typeof useScriptEditor>;

  mount(
    defineComponent({
      setup() {
        editor = useScriptEditor(() => 'script-1', () => null);

        return () => null;
      },
    }),
    { global: { plugins: [i18n, [VueQueryPlugin, { queryClient: new QueryClient() }]] } },
  );

  await editor.open();

  return editor;
}

const REQUEST = {
  files: { 'index.ts': 'bot.send("unsaved");' },
  variables: { user: 'kitte' },
  args: ['6'],
  trigger: 'chat',
  role: 'Moderator',
} as const satisfies TestRunRequest;

describe('useScriptEditor on a library', () => {
  beforeEach(() => i18n.global.mergeLocaleMessage('en', en));

  it('says after a save what has the new code and what keeps the old code', async () => {
    const editor = await openEditor();

    expect(await editor.save({ 'index.ts': 'export const a = 1;' })).toEqual({
      ok: true,
      message: `Saved. These now use the new code: Banner. ${BROKEN}`,
    });
  });

  it('says what does not work with an older version that is made live', async () => {
    const editor = await openEditor();

    expect(await editor.history.rollback('v1')).toEqual({ ok: false, message: BROKEN });
  });
});

describe('useScriptEditor save', () => {
  it('marks the line of each error when the bot refuses the save', async () => {
    state.saveRefused = true;
    const editor = await openEditor();

    expect(await editor.save({ 'index.ts': 'nope' })).toEqual({
      ok: false,
      message: 'The script does not compile.',
      errors: [{
        message: 'Cannot find name nope.',
        file: 'index.ts',
        line: 1,
      }],
    });
  });

  it('says that a saved script runs the new code', async () => {
    state.saveRefused = false;
    state.rebuilt = [];
    const editor = await openEditor();

    expect(await editor.save({ 'index.ts': 'export const a = 1;' })).toEqual({
      ok: true,
      message: 'Saved and compiled. The script now runs this version.',
    });
  });
});

describe('useScriptEditor test run', () => {
  it('runs the unsaved files of the editor, with its arguments, variables, trigger and role', async () => {
    state.posted = [];
    state.status = 200;
    const editor = await openEditor();

    await editor.testRun(REQUEST);

    expect(state.posted).toEqual([
      {
        path: '/api/v{version}/code-scripts/{id}/test-run',
        id: 'script-1',
        body: {
          variables: { user: 'kitte' },
          args: ['6'],
          trigger: 'chat',
          role: 'Moderator',
          project: { ...PROJECT, files: { 'index.ts': 'bot.send("unsaved");' } },
        },
      },
    ]);
  });

  it('answers with the run, its error placed at the file, line and column the bot named', async () => {
    state.status = 200;
    const editor = await openEditor();

    const outcome = await editor.testRun(REQUEST);

    expect(outcome).toEqual({
      ok: true,
      value: expect.objectContaining({
        success: false,
        durationMs: 12,
        chatOutput: ['hi'],
        variablesSet: { lastRoll: '4' },
        effects: [{ name: 'chat.send', argsPreview: '"hi"' }],
        errors: [{
          message: 'boom',
          file: 'index.ts',
          line: 3,
          column: 7,
        }],
      }),
    });
  });

  it('answers a refusal with the reason the bot gave', async () => {
    state.status = 429;
    const editor = await openEditor();

    const outcome = await editor.testRun(REQUEST);

    expect(outcome).toEqual({ ok: false, message: 'Slow down' });
  });

  it('answers a compile refusal with the file, line and column of each error the bot named', async () => {
    state.status = 400;
    const editor = await openEditor();

    const outcome = await editor.testRun(REQUEST);

    expect(outcome).toEqual({
      ok: false,
      message: 'Some of the input is not valid. The script does not compile. Check it and try again.',
      errors: [{
        code: 'TS2304',
        message: 'Cannot find name nope.',
        file: 'lib/util.ts',
        line: 4,
        column: 9,
      }],
    });
  });
});

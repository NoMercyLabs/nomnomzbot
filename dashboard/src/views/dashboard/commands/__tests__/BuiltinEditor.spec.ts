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
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, ref } from 'vue';

import { useBuiltins, type BuiltinCommand } from '@/api/commands';
import { i18n } from '@/i18n';

import BuiltinEditor from '../components/BuiltinEditor.vue';
import en from '../i18n/en.json';

type Options = { params?: { path?: Record<string, unknown> }; body?: Record<string, unknown> };
type Row = Record<string, unknown>;
type Call = {
  method: string;
  path: string;
  key: unknown;
  slot: unknown;
  body: Record<string, unknown> | undefined;
};

const calls: Call[] = [];
let builtins: Row[] = [];
let replies: Row[] = [];

type Answer = { data: { data: unknown }; response: { status: number; ok: boolean } };

const ok = (data: unknown): Answer => ({
  data: { data },
  response: { status: 200, ok: true },
});

const builtin = (overrides: Row = {}) =>
  ({
    builtinKey: 'uptime',
    name: '!uptime',
    isEnabled: true,
    isReserved: false,
    isAlwaysOn: false,
    speakWithTts: false,
    replyGroup: 'uptime',
    replyOverrideCount: 0,
    defaultCooldownSeconds: 5,
    defaultUserCooldownSeconds: 10,
    defaultMinPermissionLevel: 'Everyone',
    cooldownSecondsOverride: null,
    userCooldownSecondsOverride: null,
    minPermissionLevelOverride: null,
    ...overrides,
  }) as const satisfies Row;

const slot = (overrides: Row = {}): Row => ({
  builtinKey: 'uptime',
  slot: 'online',
  label: { key: 'uptime.online', text: 'Online reply' },
  description: { key: 'uptime.online.d', text: 'When the stream is live' },
  effectiveTemplate: 'Live for {uptime}',
  source: 'default',
  defaultTemplate: 'Live for {uptime}',
  toneVariations: [],
  variables: [
    {
      name: 'uptime',
      description: { key: 'v.uptime', text: 'How long the stream runs' },
      sampleValue: '1h',
    },
  ],
  isOverridden: false,
  isLocked: false,
  ...overrides,
});

const group = (slots: Row[]) =>
  ({
    builtinKey: 'uptime',
    commandKeys: ['uptime'],
    replies: slots,
  }) as const satisfies Row;

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => {
      if (path.endsWith('/builtins/replies'))
        return ok(replies.map((entry) => ({ ...entry })));

      if (path.endsWith('/builtins'))
        return ok(builtins.map((entry) => ({ ...entry })));

      return ok(null);
    },
    PUT: async (path: string, options?: Options) => write('PUT', path, options),
    PATCH: async (path: string, options?: Options) => write('PATCH', path, options),
    DELETE: async (path: string, options?: Options) => write('DELETE', path, options),
  },
}));

function write(
  method: string,
  path: string,
  options?: Options,
): { response: { status: number; ok: boolean } } {
  calls.push({
    method,
    path,
    key: options?.params?.path?.builtinKey,
    slot: options?.params?.path?.slot,
    body: options?.body,
  });

  if (path.endsWith('/settings') && method === 'PUT') {
    builtins[0] = {
      ...builtins[0],
      cooldownSecondsOverride: options?.body?.cooldownSeconds ?? null,
      userCooldownSecondsOverride: options?.body?.userCooldownSeconds ?? null,
      minPermissionLevelOverride: options?.body?.minPermissionLevel ?? null,
    };
  }

  return { response: { status: 200, ok: true } };
}

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

const Harness = defineComponent({
  setup() {
    const rows = useBuiltins('c1');

    return () => {
      const row = rows.data.value?.[0] as BuiltinCommand | undefined;

      return row
        ? h(BuiltinEditor, { builtin: row })
        : null;
    };
  },
});

let mounted: VueWrapper | null = null;

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

async function open(): Promise<void> {
  const pinia = createPinia();

  setActivePinia(pinia);

  mounted = mount(Harness, {
    attachTo: document.body,
    global: {
      plugins: [
        i18n,
        pinia,
        [
          VueQueryPlugin,
          { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) },
        ],
      ],
    },
  });

  await settle();
}

const editor = (): HTMLElement =>
  document.body.querySelector<HTMLElement>('[data-builtin-editor]') as HTMLElement;
const input = (label: string): HTMLInputElement =>
  editor().querySelector<HTMLInputElement>(`[aria-label="${label}"]`) as HTMLInputElement;
const button = (label: string): HTMLButtonElement =>
  [...editor().querySelectorAll<HTMLButtonElement>('button')].find(
    (item) => item.textContent?.trim() === label || item.getAttribute('aria-label') === label,
  ) as HTMLButtonElement;
const replyBox = (): HTMLTextAreaElement =>
  editor().querySelector<HTMLTextAreaElement>('textarea') as HTMLTextAreaElement;
const writes = (): Call[] => calls.filter((call) => call.method !== 'GET');

async function type(el: HTMLInputElement | HTMLTextAreaElement, value: string): Promise<void> {
  el.value = value;
  el.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

async function click(el: HTMLElement): Promise<void> {
  el.click();
  await settle();
}

beforeEach(() => {
  calls.length = 0;
  builtins = [builtin()];
  replies = [group([slot()])];
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

describe('BuiltinEditor', () => {
  it('draws no empty hint row under a reply box that has nothing to say', async () => {
    await open();

    const hintRows = editor()
      .querySelector('textarea')!
      .closest('.grid > [data-slot="field"]')!
      .querySelectorAll('div.min-h-9');

    expect(hintRows).toHaveLength(0);
  });

  it('shows every setting with the catalog defaults, view-only, before Customize', async () => {
    await open();

    expect(input('Chat cooldown (seconds)').value).toBe('5');
    expect(input('Chat cooldown (seconds)').disabled).toBe(true);
    expect(input('Per-person cooldown (seconds)').value).toBe('10');
    expect(input('Per-person cooldown (seconds)').disabled).toBe(true);
    expect(editor().querySelector<HTMLButtonElement>('[role="combobox"]')!.disabled).toBe(true);
    expect(replyBox().value).toBe('Live for {uptime}');
    expect(replyBox().disabled).toBe(true);
    expect(editor().textContent).toContain('Online reply');
    expect(editor().textContent).toContain('{uptime}');
    expect(button('Customize')).toBeDefined();
    expect(button('Save changes')).toBeUndefined();
    expect(writes()).toEqual([]);
  });

  it('makes the fields editable after Customize and says each one overrides the default', async () => {
    await open();
    await click(button('Customize'));

    expect(input('Chat cooldown (seconds)').disabled).toBe(false);
    expect(replyBox().disabled).toBe(false);
    expect(button('Customize')).toBeUndefined();

    await type(input('Chat cooldown (seconds)'), '30');

    expect(editor().textContent).toContain('Overrides the default (5)');
    expect(writes()).toEqual([]);
  });

  // Owner 2026-12-24, on !stats: "i enabled customization and enabled read out loud but its not changed".
  // The bot kept picking other texts of the set, and the page showed only the first one.
  describe('a reply with a set of texts', () => {
    const lines = ['Live for {uptime}', 'Up for {uptime}', '{uptime} and counting'] as const;
    const shownSet = (): string[] =>
      [...editor().querySelectorAll('[data-reply-set] li')].map((item) => item.textContent ?? '');

    beforeEach(() => {
      replies = [group([slot({ source: 'tone', toneVariations: [...lines] })])];
    });

    it('names the other texts the bot can pick, before and after Customize', async () => {
      await open();

      expect(replyBox().value).toBe(lines[0]);
      expect(shownSet()).toEqual([lines[1], lines[2]]);
      expect(button('Always use the reply above')).toBeUndefined();

      await click(button('Customize'));

      expect(shownSet()).toEqual([lines[1], lines[2]]);
      expect(button('Always use the reply above')).toBeDefined();
    });

    it('keeps the shown text as the only one with one press', async () => {
      await open();
      await click(button('Customize'));
      await click(button('Always use the reply above'));

      expect(writes().map(({ method, slot: name, body }) => [method, name, body])).toEqual([
        ['PUT', 'online', { template: lines[0] }],
      ]);
    });

    it('shows a kept text as fixed, and a new text as fixed while it waits', async () => {
      await open();
      await click(button('Customize'));
      await type(replyBox(), 'My own words');

      expect(shownSet()).toEqual([]);
      expect(editor().textContent).toContain('The bot always says this.');

      mounted!.unmount();
      builtins = [builtin({ replyOverrideCount: 1 })];

      replies = [
        group([
          slot({
            source: 'channel',
            toneVariations: [...lines],
            isOverridden: true,
          }),
        ]),
      ];

      await open();

      expect(shownSet()).toEqual([]);
      expect(editor().textContent).toContain('The bot always says this.');
      expect(button('Back to default: Online reply').className).not.toContain('invisible');
    });

    it('saves the first text of the set as a choice, not as the way back to random', async () => {
      replies = [
        group([
          slot({
            effectiveTemplate: 'My own words',
            source: 'channel',
            toneVariations: [...lines],
            isOverridden: true,
          }),
        ]),
      ];

      builtins = [builtin({ replyOverrideCount: 1 })];
      await open();
      await type(replyBox(), lines[0]);
      await click(button('Save changes'));

      expect(writes().map(({ method, body }) => [method, body])).toEqual([
        ['PUT', { template: lines[0] }],
      ]);
    });
  });

  // Owner 2026-11-19: Save sticks to the bottom of the scroll area and is primary only while a change waits.
  it('keeps Save in a sticky footer and turns it primary only while a change waits', async () => {
    await open();
    await click(button('Customize'));

    const footer = button('Save changes').closest('footer');

    expect(footer?.classList.contains('sticky')).toBe(true);
    expect(footer?.classList.contains('bottom-0')).toBe(true);
    expect(button('Save changes').dataset.variant).toBe('outline');

    await type(input('Chat cooldown (seconds)'), '30');

    expect(button('Save changes').dataset.variant).toBe('default');
  });

  it('saves the exact settings, reply and read-aloud bodies, and the cache follows', async () => {
    await open();
    await click(button('Customize'));
    await type(input('Chat cooldown (seconds)'), '30');
    await type(replyBox(), 'Up for {uptime} now');

    await click(
      editor().querySelector<HTMLButtonElement>('[role="checkbox"][aria-label="Read it aloud"]')!,
    );

    await click(button('Save changes'));

    const settings = writes().find((call) => call.path.endsWith('/settings'))!;
    const replyCall = writes().find((call) => call.path.endsWith('/replies/{slot}'))!;
    const tts = writes().find((call) => call.path.endsWith('/tts'))!;

    expect(settings.method).toBe('PUT');
    expect(settings.key).toBe('uptime');

    expect(settings.body).toEqual({
      cooldownSeconds: 30,
      userCooldownSeconds: null,
      minPermissionLevel: null,
    });

    expect(replyCall.method).toBe('PUT');
    expect(replyCall.slot).toBe('online');
    expect(replyCall.body).toEqual({ template: 'Up for {uptime} now' });
    expect(tts.method).toBe('PUT');
    expect(tts.body).toEqual({ enabled: true });
    expect(editor().textContent).toContain('Overrides the default (5)');
  });

  it('sends the server reset shapes: a null field in the settings body, DELETE for a reply', async () => {
    builtins = [builtin({ cooldownSecondsOverride: 30, replyOverrideCount: 1 })];

    replies = [group([slot({ effectiveTemplate: 'Own words', isOverridden: true })])];

    await open();

    expect(button('Customize')).toBeUndefined();
    expect(input('Chat cooldown (seconds)').value).toBe('30');
    expect(replyBox().value).toBe('Own words');

    // A text button is at least the 36px default size, never the 32px sm one.
    expect(button('Back to default: Chat cooldown (seconds)')!.getAttribute('data-size')).not.toBe(
      'sm',
    );

    expect(button('Back to default: Online reply')!.getAttribute('data-size')).not.toBe('sm');

    await click(button('Back to default: Chat cooldown (seconds)'));
    const settings = writes().find((call) => call.path.endsWith('/settings'))!;

    expect(settings.method).toBe('PUT');

    expect(settings.body).toEqual({
      cooldownSeconds: null,
      userCooldownSeconds: null,
      minPermissionLevel: null,
    });

    await click(button('Back to default: Online reply'));
    const reset = writes().find(
      (call) => call.path.endsWith('/replies/{slot}') && call.method === 'DELETE',
    )!;

    expect(reset.slot).toBe('online');
    expect(reset.key).toBe('uptime');
  });

  it('counts the role and each cooldown as its own change', async () => {
    Element.prototype.hasPointerCapture = (): boolean => false;
    Element.prototype.releasePointerCapture = (): void => undefined;
    Element.prototype.scrollIntoView = (): void => undefined;
    await open();
    await click(button('Customize'));

    await type(input('Chat cooldown (seconds)'), '30');
    await type(input('Per-person cooldown (seconds)'), '40');

    editor()
      .querySelector<HTMLElement>('[role="combobox"]')!
      .dispatchEvent(
        new PointerEvent('pointerdown', {
          bubbles: true,
          button: 0,
          pointerType: 'mouse',
        }),
      );

    await settle();

    const moderator = [...document.body.querySelectorAll<HTMLElement>('[role="option"]')].find(
      (option) => option.textContent?.trim() === 'Moderators',
    )!;

    moderator.dispatchEvent(
      new PointerEvent('pointerup', {
        bubbles: true,
        button: 0,
        pointerType: 'mouse',
      }),
    );

    await settle();

    expect(editor().querySelector('[data-unsaved]')!.textContent).toBe('Unsaved changes');
  });

  it('names the default role with the same words as the role list', async () => {
    builtins = [builtin({ defaultMinPermissionLevel: 'Subscriber' })];
    await open();
    await click(button('Customize'));

    expect(editor().textContent).toContain('Using the default');

    builtins = [builtin({
      defaultMinPermissionLevel: 'Subscriber',
      minPermissionLevelOverride: 'Moderator',
    })];

    mounted!.unmount();
    document.body.innerHTML = '';
    await open();

    expect(editor().textContent).toContain('Overrides the default (Twitch subscribers)');
  });

  it('resets a customized built-in to its defaults after a confirm that names what is lost', async () => {
    builtins = [builtin({
      cooldownSecondsOverride: 30,
      replyOverrideCount: 2,
      isEnabled: false,
    })];

    replies = [group([slot({ effectiveTemplate: 'Own words', isOverridden: true })])];

    await open();

    expect(button('Reset to default')!.dataset.variant).toBe('outline');
    await click(button('Reset to default'));
    expect(writes()).toHaveLength(0);

    const dialog = document.body
      .querySelector<HTMLElement>('[data-confirm-action]')!
      .closest('[role="alertdialog"], [role="dialog"]')!;

    expect(dialog.textContent).toContain('Chat cooldown');
    expect(dialog.textContent).toContain('Reply wording');
    expect(dialog.textContent).toContain('Turned back on');
    expect(dialog.textContent).not.toContain('Per-person cooldown');

    await click(document.body.querySelector<HTMLButtonElement>('[data-confirm-action]')!);
    const reset = writes()[0]!;

    expect(reset.method).toBe('DELETE');
    expect(reset.path.endsWith('/builtins/{builtinKey}/settings')).toBe(true);
    expect(reset.key).toBe('uptime');
  });

  it('offers no reset for a built-in that already runs on its defaults', async () => {
    await open();

    expect(button('Reset to default')).toBeUndefined();
  });

  it('keeps a reserved built-in locked with its reason, and a locked reply view-only', async () => {
    builtins = [builtin({ isReserved: true })];
    await open();

    expect(editor().textContent).toContain('data-rights command');
    expect(button('Customize').disabled).toBe(true);
    expect(input('Chat cooldown (seconds)').disabled).toBe(true);

    mounted!.unmount();
    document.body.innerHTML = '';
    builtins = [builtin({ cooldownSecondsOverride: 30 })];
    replies = [group([slot({ isLocked: true })])];
    await open();

    expect(input('Chat cooldown (seconds)').disabled).toBe(false);
    expect(replyBox().disabled).toBe(true);
  });

  it('gives an always-on system command no on/off switch, but keeps its settings editable', async () => {
    builtins = [builtin({ isAlwaysOn: true })];
    await open();

    expect(editor().textContent).not.toContain(en.dashboard.commands.builtin.enabled);
    expect(button('Customize').disabled).toBe(false);
  });
});

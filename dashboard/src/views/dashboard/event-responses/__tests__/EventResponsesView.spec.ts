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
import { createPinia, setActivePinia, type Pinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createMemoryHistory, createRouter, createWebHistory, type Router, type RouterHistory } from 'vue-router';

import { position, pressBack } from '@/__tests__/backHistory';
import { eventResponsesKey } from '@/api/eventResponses';
import { chooseTarget, openTargetPicker } from '@/components/layout/__tests__/targetPickerDom';
import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import EventResponsesView from '../EventResponsesView.vue';

type Options = {
  params?: { path?: Record<string, unknown>; query?: Record<string, unknown> };
  body?: Record<string, unknown>;
};
type Call = {
  method: string;
  path: string;
  eventType: unknown;
  query: Record<string, unknown> | undefined;
  body: Record<string, unknown> | undefined;
};
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};
type Row = Record<string, unknown>;

const calls: Call[] = [];
let rows: Row[] = [];
let refusePut: string | null = null;
let held: string[] = ['eventresponses:read', 'eventresponses:write'];

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });

const response = (eventType: string, overrides: Row = {}) => ({
  id: `id-${eventType}`,
  eventType,
  isEnabled: true,
  responseType: 'chat_message',
  message: 'Welcome {user}!',
  pipelineId: null,
  metadata: {},
  followsPlatformDefault: false,
  speakWithTts: false,
  toneLines: [],
  speaksInTone: false,
  updatedAt: '2026-10-01T10:00:00Z',
  createdAt: '2026-10-01T10:00:00Z',
  ...overrides,
}) as const satisfies Row;

function read(path: string, options?: Options): Answer {
  const eventType = options?.params?.path?.eventType;

  if (path.endsWith('/roles/effective/me'))
    return ok({ heldActionKeys: held });

  if (path.endsWith('/catalog'))
    return ok([{
      eventType: 'channel.follow',
      defaultTemplate: 'x',
      variables: ['user'],
    }]);

  if (typeof eventType === 'string')
    return ok(rows.find((row) => row.eventType === eventType));

  if (path.endsWith('/event-responses'))
    return ok(rows);

  if (path.endsWith('/commands'))
    return ok([{ id: 'c1', name: 'hello' }]);

  if (path.endsWith('/pipelines/actions'))
    return ok({ actions: [sendMessage], conditions: [] });

  if (path.endsWith('/pipelines/{id}'))
    return ok(welcomeFlow);

  if (path.endsWith('/pipelines'))
    return ok([{ id: 'p1', name: 'Welcome flow' }]);

  return ok([]);
}

const sendMessage = {
  type: 'send_message',
  category: { key: 'pipeline.category.chat' },
  description: { key: 'pipeline.send_message.description' },
  fields: [],
};

function stepOf(id: string, order: number) {
  return {
    id,
    parent_step_id: null,
    branch: null,
    block_kind: null,
    block_config: null,
    order,
    action: { type: 'send_message', message: `line ${id}` },
    condition: null,
    continue_on_error: false,
    stop_on_match: false,
  };
}

const welcomeFlow = {
  id: 'p1',
  name: 'Welcome flow',
  description: null,
  isEnabled: true,
  triggerCount: 1,
  inputs: [],
  graph: { steps: [stepOf('a', 0), stepOf('b', 1)] },
};

function write(method: string, path: string, options?: Options): Answer {
  const eventType = options?.params?.path?.eventType;

  calls.push({
    method,
    path,
    eventType,
    query: options?.params?.query,
    body: options?.body,
  });

  if (method === 'PUT' && refusePut)
    return { error: { message: refusePut }, response: { status: 400, ok: false } };

  if (method === 'PUT' && path.endsWith('/pipelines/{id}'))
    return ok({ ...welcomeFlow, ...options?.body });

  if (method === 'PUT') {
    rows = rows.map((row) =>
      row.eventType === eventType
        ? {
            ...row,
            ...options?.body,
            followsPlatformDefault: false,
          }
        : row);
  }

  if (method === 'POST' && path.endsWith('/reset')) {
    rows = rows.map((row) =>
      row.eventType === eventType
        ? {
            ...row,
            followsPlatformDefault: true,
            message: 'Default hello',
          }
        : row);
  }

  return { response: { status: 200, ok: true } };
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options) => read(path, options),
    POST: async (path: string, options?: Options) => write('POST', path, options),
    PUT: async (path: string, options?: Options) => write('PUT', path, options),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;
let router: Router;
let pinia: Pinia;
let queries: QueryClient;

beforeEach(() => {
  localStorage.clear();
  calls.length = 0;
  held = ['eventresponses:read', 'eventresponses:write'];

  rows = [
    response('channel.follow'),
    response('channel.raid', {
      isEnabled: false,
      message: 'Raid from {user}',
      followsPlatformDefault: true,
    }),
  ];

  refusePut = null;
  pinia = createPinia();
  setActivePinia(pinia);
  queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

async function open(
  url: string = '/app/event-responses',
  history: RouterHistory = createMemoryHistory(),
  before?: string,
): Promise<void> {
  router = createRouter({
    history,
    routes: [
      {
        path: '/app/event-responses',
        name: 'dashboard-event-responses',
        component: { template: '<div />' },
      },
      { path: '/home', component: { template: '<div />' } },
    ],
  });

  if (before) {
    await router.push(before);
  }

  await router.push(url);

  mounted = mount(EventResponsesView, {
    attachTo: document.body,
    global: { plugins: [i18n, pinia, router, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

const rowTypes = (): (string | undefined)[] =>
  [...document.body.querySelectorAll<HTMLElement>('[data-event-row]')].map(
    (row) => row.dataset.eventType,
  );
const rowOf = (eventType: string): HTMLElement =>
  document.body.querySelector(`[data-event-type="${eventType}"]`) as HTMLElement;
const editor = (): HTMLElement | null => document.body.querySelector('[data-event-editor]');
const buttonByText = (label: string): HTMLButtonElement =>
  [...document.body.querySelectorAll<HTMLButtonElement>('button')].find(
    (b) => b.textContent?.trim() === label,
  ) as HTMLButtonElement;
const switchOf = (title: string): HTMLButtonElement =>
  [...document.body.querySelectorAll<HTMLElement>('[data-slot="setting-row"], label')]
    .find((row) => row.textContent?.includes(title))
    ?.querySelector('button[role="switch"]') as HTMLButtonElement;
const messageBox = (): HTMLTextAreaElement =>
  editor()!.querySelector('textarea') as HTMLTextAreaElement;
const replyLines = (): (string | undefined)[] =>
  [...editor()!.querySelectorAll<HTMLElement>('[data-reply-line] [data-reply-text]')].map(
    (line) => line.textContent?.trim(),
  );
const writes = (method: string): Call[] => calls.filter((call) => call.method === method);

async function type(el: HTMLTextAreaElement, value: string): Promise<void> {
  el.value = value;
  el.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

async function click(el: HTMLElement): Promise<void> {
  el.click();
  await settle();
}

// The reaction choice words load on their own, so under load the buttons are unlabeled for a moment.
async function pressMode(label: string): Promise<void> {
  await vi.waitFor(() => expect(buttonByText(label)).toBeDefined());
  await click(buttonByText(label));
}

describe('Event responses page', () => {
  // A to Z by the event's name in words: "Incoming raid" before "New follower".
  it('lists every event type of the channel', async () => {
    await open();

    expect(rowTypes()).toEqual(['channel.raid', 'channel.follow']);
  });

  // Owner 2026-12-06: every list page sorts the same way ("dude.... CONSISTENCY!!!!!!").
  it('sorts by name or by last edit, and flips the order', async () => {
    rows = [
      response('channel.follow', { updatedAt: '2026-10-03T10:00:00Z' }),
      response('channel.raid'),
    ];

    await open();

    const sort = document.body.querySelector<HTMLElement>('[data-list-sort]')!;

    const choose = async (label: string): Promise<void> => {
      [...sort.querySelectorAll<HTMLElement>('button')].find((button) => button.textContent?.trim() === label)!.click();
      await flushPromises();
    };

    sort.querySelector<HTMLElement>('[data-list-sort-flip]')!.click();
    await flushPromises();
    expect(rowTypes()).toEqual(['channel.follow', 'channel.raid']);

    await choose('Last edited');
    expect(rowTypes()).toEqual(['channel.follow', 'channel.raid']);

    sort.querySelector<HTMLElement>('[data-list-sort-flip]')!.click();
    await flushPromises();
    expect(rowTypes()).toEqual(['channel.raid', 'channel.follow']);
  });

  it('opens an event in the editor with its saved message', async () => {
    await open();
    await click(rowOf('channel.raid'));

    expect(editor()).not.toBeNull();
    expect(messageBox().value).toBe('Raid from {user}');
  });

  // Live 2026-12-10: "Cannot access before initialization" when the response was already loaded.
  it('opens an event again from the cache without a crash', async () => {
    const errors: unknown[] = [];

    await open();

    mounted!.vm.$.appContext.config.errorHandler = (error: unknown): void => {
      errors.push(error);
    };

    await click(rowOf('channel.raid'));
    await click(rowOf('channel.follow'));
    await click(rowOf('channel.raid'));

    expect(errors).toEqual([]);
    expect(messageBox().value).toBe('Raid from {user}');
  });

  it('turns an event off at once from the switch', async () => {
    await open();
    await click(rowOf('channel.follow'));
    await click(switchOf('Enabled'));

    expect(writes('PUT').map((call) => [call.eventType, call.body])).toEqual([
      ['channel.follow', { isEnabled: false }],
    ]);

    expect(rowOf('channel.follow').textContent).toContain('Off');
  });

  it('turns an event off from its row, without opening it', async () => {
    await open();
    await click(document.body.querySelector<HTMLElement>('[role="switch"][aria-label="New follower"]')!);

    expect(writes('PUT').map((call) => [call.eventType, call.body])).toEqual([
      ['channel.follow', { isEnabled: false }],
    ]);

    expect(rowOf('channel.follow').textContent).toContain('Off');
    expect(editor()).toBeNull();
  });

  it('says why when the bot refuses the switch of a row', async () => {
    refusePut = 'The event is locked.';
    await open();
    await click(document.body.querySelector<HTMLElement>('[role="switch"][aria-label="New follower"]')!);

    expect(document.body.querySelector('[data-action-error]')?.textContent).toContain('The event is locked.');
    expect(rowOf('channel.follow').textContent).not.toContain('Off');
  });

  it('saves only the changed message', async () => {
    await open();
    await click(rowOf('channel.follow'));
    await type(messageBox(), 'Hi {user}, welcome in');
    await click(buttonByText('Save changes'));

    expect(writes('PUT')).toHaveLength(1);
    expect(writes('PUT')[0]!.body).toEqual({ message: 'Hi {user}, welcome in' });
  });

  it('shows the message or the pipeline picker, never both', async () => {
    await open();
    await click(rowOf('channel.follow'));
    expect(editor()!.querySelector('textarea')).not.toBeNull();
    expect(editor()!.querySelector('[data-reply-pipeline]')).toBeNull();

    await pressMode('Actions');

    expect(editor()!.querySelector('textarea')).toBeNull();
    expect(editor()!.querySelector('[data-reply-pipeline]')).not.toBeNull();
  });

  it('offers Read it aloud only for a text reply, never for a pipeline', async () => {
    await open();
    await click(rowOf('channel.follow'));
    expect(switchOf('Read it aloud')).toBeDefined();

    await pressMode('Actions');

    expect(switchOf('Read it aloud')).toBeUndefined();
  });

  // Owner 2026-12-06: "why are there 2 save buttons?" The steps of the picked pipeline save with Save changes.
  it('saves changed pipeline steps with Save changes, and shows no second Save', async () => {
    held = [...held, 'pipelines:read', 'pipelines:write'];
    rows = [response('channel.follow', { responseType: 'pipeline', pipelineId: 'p1' })];

    await open();
    await click(rowOf('channel.follow'));

    await vi.waitFor(() => {
      expect(editor()!.querySelectorAll('[data-step]').length).toBe(2);
    }, { timeout: 5000 });

    editor()!.querySelector('[data-step-id="a"] [data-step-handle]')!.dispatchEvent(
      new KeyboardEvent('keydown', {
        key: 'ArrowDown',
        altKey: true,
        bubbles: true,
        cancelable: true,
      }),
    );

    await flushPromises();

    expect(editor()!.querySelector('[data-steps-save]')).toBeNull();

    const save = buttonByText('Save changes');

    expect(save.disabled).toBe(false);

    await click(save);

    await vi.waitFor(() => {
      expect(writes('PUT').filter((call) => call.path.endsWith('/pipelines/{id}'))).toHaveLength(1);
    }, { timeout: 5000 });

    // Only the steps changed, so the event response itself is not written.
    expect(writes('PUT').filter((call) => call.eventType !== undefined)).toHaveLength(0);
  });

  it('opens a pipeline response in Full mode and saves Simple as a chat message with the pipeline cleared', async () => {
    rows = [response('channel.follow', { responseType: 'pipeline', pipelineId: 'p1' })];

    await open();
    await click(rowOf('channel.follow'));
    expect(editor()!.querySelector('textarea')).toBeNull();

    await pressMode('Text');
    expect(messageBox().value).toBe('Welcome {user}!');

    await click(buttonByText('Save changes'));

    expect(writes('PUT')[0]!.body).toEqual({
      responseType: 'chat_message',
      pipelineId: '00000000-0000-0000-0000-000000000000',
    });
  });

  it('saves a chat message switched to Full pipeline as the pipeline type with its pipeline, and no message', async () => {
    rows = [response('channel.follow', { pipelineId: 'p1' })];

    await open();
    await click(rowOf('channel.follow'));
    await pressMode('Actions');
    await click(buttonByText('Save changes'));

    expect(writes('PUT')[0]!.body).toEqual({
      responseType: 'pipeline',
      target: { kind: 1, id: 'p1' },
    });
  });

  it('shows a command the response is bound to when it opens in the editor', async () => {
    rows = [response('channel.follow', {
      responseType: 'pipeline',
      target: { kind: 0, id: 'c1' },
    })];

    await open();
    await click(rowOf('channel.follow'));

    expect(editor()!.querySelector('[data-target-picker]')!.textContent).toContain('!hello');
  });

  it('sends a command target when a command is chosen instead of a pipeline', async () => {
    Element.prototype.hasPointerCapture = (): boolean => false;
    Element.prototype.releasePointerCapture = (): void => undefined;
    Element.prototype.scrollIntoView = (): void => undefined;

    await open();
    await click(rowOf('channel.follow'));
    await pressMode('Actions');

    await openTargetPicker(editor()!);
    await chooseTarget('!hello');
    await settle();
    await click(buttonByText('Save changes'));

    expect(writes('PUT')[0]!.body).toEqual({
      responseType: 'pipeline',
      target: { kind: 0, id: 'c1' },
    });
  });

  it('keeps the draft and shows the reason when the bot refuses the save', async () => {
    refusePut = 'Message too long';
    await open();
    await click(rowOf('channel.follow'));
    await type(messageBox(), 'Changed');
    await click(buttonByText('Save changes'));

    expect(editor()!.querySelector('[role="alert"]')?.textContent).toContain('Message too long');
    expect(messageBox().value).toBe('Changed');
  });

  it('restores the platform default through the reset call', async () => {
    await open();
    await click(rowOf('channel.follow'));
    await click(buttonByText('Reset to default'));

    expect(writes('POST')).toHaveLength(0);
    expect(document.body.textContent).toContain('Welcome {user}!');

    await click(document.body.querySelector<HTMLButtonElement>('[data-confirm-action]')!);

    expect(writes('POST').map((call) => [call.eventType, call.path.endsWith('/reset')])).toEqual([
      ['channel.follow', true],
    ]);

    expect(messageBox().value).toBe('Default hello');
  });

  it('sends confirm with the reset the person confirmed, and says which binding the reset unbinds', async () => {
    rows = [response('channel.follow', {
      responseType: 'pipeline',
      pipelineId: 'p-follow',
      target: {
        kind: 1,
        id: 'p-follow',
      },
    })];

    await open();
    await click(rowOf('channel.follow'));
    await click(buttonByText('Reset to default'));

    expect(document.body.textContent).toContain('The pipeline this event runs is unbound.');

    await click(document.body.querySelector<HTMLButtonElement>('[data-confirm-action]')!);

    expect(writes('POST').map((call) => call.query)).toEqual([{ confirm: true }]);
  });

  it('shows no control that cannot work', async () => {
    await open();
    await click(rowOf('channel.follow'));

    expect(buttonByText('Send a test')).toBeUndefined();
    expect(editor()!.textContent).not.toContain('Not available yet');
    expect(editor()!.querySelector('[data-helper-toggle]')).toBeNull();
  });

  it('shows an event another dashboard added once the live signal marks the list stale', async () => {
    await open();

    rows.push(response('channel.cheer'));
    await queries.invalidateQueries({ queryKey: eventResponsesKey('c1') });
    await settle();

    expect(rowTypes()).toContain('channel.cheer');
  });
});

describe('Event response reply delivery', () => {
  const chosen = (): string | undefined =>
    editor()!.querySelector('[data-reply-delivery] [data-state="on"]')?.textContent?.trim();

  it('shows the reply delivery field next to the message of an event response', async () => {
    await open();
    await click(rowOf('channel.follow'));

    expect(editor()!.querySelector('[data-reply-delivery]')).not.toBeNull();
  });

  it('shows Twitch chat for a response that has no stored delivery, and saves nothing for it', async () => {
    await open();
    await click(rowOf('channel.follow'));

    expect(chosen()).toBe('Twitch chat');
    expect(buttonByText('Save changes').disabled).toBe(true);
    expect(writes('PUT')).toHaveLength(0);
  });

  it('shows the stored target of a response when it opens', async () => {
    rows = [response('channel.follow', { replyDelivery: { target: 'both', html: false } })];

    await open();
    await click(rowOf('channel.follow'));

    expect(chosen()).toBe('Both');
  });

  it('sends the new delivery when the target changes, and no other field', async () => {
    await open();
    await click(rowOf('channel.follow'));

    await click(
      [...editor()!.querySelectorAll<HTMLButtonElement>('[data-reply-delivery] button')].find(
        (b) => b.textContent?.trim() === 'Chat overlay',
      )!,
    );

    await click(buttonByText('Save changes'));

    expect(writes('PUT')[0]!.body).toEqual({ replyDelivery: { target: 'overlay', html: false } });
  });

  it('keeps the stored delivery when another field changes', async () => {
    rows = [response('channel.follow', { replyDelivery: { target: 'overlay', html: true } })];

    await open();
    await click(rowOf('channel.follow'));
    await type(messageBox(), 'Hi {user}, welcome in');
    await click(buttonByText('Save changes'));

    expect(writes('PUT')[0]!.body).toEqual({ message: 'Hi {user}, welcome in' });
  });
});

describe('Event response screen says what is true', () => {
  const saved = [
    ['its own text', {
      message: 'Hi {user}, welcome in',
      speakWithTts: true,
      replyDelivery: {
        target: 'both',
        html: true,
      },
    }],
    ['a bound pipeline', {
      responseType: 'pipeline',
      pipelineId: 'p1',
      target: {
        kind: 1,
        id: 'p1',
      },
    }],
    ['a bound command', {
      responseType: 'pipeline',
      target: {
        kind: 0,
        id: 'c1',
      },
    }],
  ] as const;

  it.each(saved)('changes nothing when %s is opened and saved as it is', async (_name, row) => {
    rows = [response('channel.follow', row)];

    await open();
    await click(rowOf('channel.follow'));

    const save = buttonByText('Save changes');

    expect(save.disabled).toBe(true);
    await click(save);
    expect(writes('PUT')).toHaveLength(0);
  });

  it('saves Nothing over a saved target, which clears it', async () => {
    Element.prototype.hasPointerCapture = (): boolean => false;
    Element.prototype.releasePointerCapture = (): void => undefined;
    Element.prototype.scrollIntoView = (): void => undefined;

    rows = [response('channel.follow', {
      responseType: 'pipeline',
      target: {
        kind: 0,
        id: 'c1',
      },
    })];

    await open();
    await click(rowOf('channel.follow'));
    await openTargetPicker(editor()!);
    await chooseTarget('Nothing');
    await settle();

    expect(buttonByText('Save changes').disabled).toBe(false);
    await click(buttonByText('Save changes'));

    expect(writes('PUT')[0]!.body).toEqual({ target: { kind: 1, id: '' } });
  });

  it('names every setting the reset changes on an enabled, spoken response', async () => {
    rows = [response('channel.follow', {
      speakWithTts: true,
      replyDelivery: {
        target: 'overlay',
        html: false,
      },
    })];

    await open();
    await click(rowOf('channel.follow'));
    await click(buttonByText('Reset to default'));

    const dialog = document.body.querySelector('[role="alertdialog"]')!.textContent;

    expect(dialog).toContain('On or off goes back to how this event starts');
    expect(dialog).toContain('Read it aloud goes back to the platform default');
    expect(dialog).toContain('The reply goes back to Twitch chat');
  });

  it('warns that a reset ends the stream after a raid, for Outgoing raid only', async () => {
    const warning = 'ends your stream after each raid you send, once the raid has gone through';

    rows = [response('channel.raid.out'), response('channel.raid.start')];

    await open();
    await click(rowOf('channel.raid.out'));
    await click(buttonByText('Reset to default'));

    expect(document.body.querySelector('[role="alertdialog"]')!.textContent).toContain(warning);

    mounted!.unmount();
    await open();
    await click(rowOf('channel.raid.start'));
    await click(buttonByText('Reset to default'));

    expect(document.body.querySelector('[role="alertdialog"]')!.textContent).not.toContain(warning);
  });

  it('does not call an untouched Cheer or Incoming raid your own text', async () => {
    rows = [
      response('channel.cheer', {
        responseType: 'pipeline',
        message: null,
      }),
      response('channel.raid', {
        responseType: 'pipeline',
        message: null,
      }),
    ];

    await open();

    for (const eventType of ['channel.cheer', 'channel.raid']) {
      expect(rowOf(eventType).textContent).not.toContain('Your own text');
      expect(rowOf(eventType).textContent).toContain('Runs actions');
    }
  });
});

describe('Event responses permission gating', () => {
  it('shows a reader the event list and no editor for the open event', async () => {
    held = ['eventresponses:read'];
    await open('/app/event-responses?event=channel.follow');

    expect(rowTypes()).toContain('channel.follow');
    expect(editor()).toBeNull();
  });

  it('shows a person with eventresponses:write the editor for the open event', async () => {
    await open('/app/event-responses?event=channel.follow');

    expect(editor()).not.toBeNull();
  });

  it('names an event in words, not from its key', async () => {
    const redemption = 'channel.channel_points_custom_reward_redemption.add';

    rows = [response(redemption)];
    await open();

    expect(rowOf(redemption).textContent).toContain('Reward redeemed');
    expect(rowOf(redemption).textContent).not.toContain('Channel points custom');
  });

  it('lists the lines the bot picks from while the event follows the default', async () => {
    rows = [
      response('channel.raid', {
        followsPlatformDefault: true,
        toneLines: ['Raid from {user}!', 'Here comes {user}!'],
      }),
    ];

    await open('/app/event-responses?event=channel.raid');

    expect(replyLines()).toEqual(['Raid from {user}!', 'Here comes {user}!']);
    expect(editor()!.querySelector('[data-reply-source]')?.textContent).toContain('Platform default');
    expect(editor()!.querySelector('textarea')).toBeNull();
  });

  it('starts a line of the channel own from the default line that was picked, and saves it', async () => {
    rows = [
      response('channel.raid', {
        followsPlatformDefault: true,
        message: null,
        toneLines: ['Raid from {user}!', 'Here comes {user}!'],
      }),
    ];

    await open('/app/event-responses?event=channel.raid');
    await click(editor()!.querySelectorAll<HTMLButtonElement>('[data-reply-line] button')[1]!);

    expect(messageBox().value).toBe('Here comes {user}!');
    expect(editor()!.textContent).toContain('replaces the 2 default lines');

    await type(messageBox(), 'Here comes {user} and friends!');
    await click(buttonByText('Save changes'));

    expect(writes('PUT').map((call) => call.body)).toEqual([
      { message: 'Here comes {user} and friends!' },
    ]);
  });

  it('puts the default lines back when the picked line is discarded', async () => {
    rows = [
      response('channel.raid', {
        followsPlatformDefault: true,
        message: null,
        toneLines: ['Raid from {user}!', 'Here comes {user}!'],
      }),
    ];

    await open('/app/event-responses?event=channel.raid');
    await click(editor()!.querySelector<HTMLButtonElement>('[data-reply-line] button')!);
    await click(buttonByText('Discard'));

    expect(replyLines()).toEqual(['Raid from {user}!', 'Here comes {user}!']);
    expect(writes('PUT')).toHaveLength(0);
  });

  it('shows the line of the channel own as the one editable line, not as a default', async () => {
    rows = [response('channel.follow', { toneLines: [] })];

    await open('/app/event-responses?event=channel.follow');

    expect(replyLines()).toEqual([]);
    expect(messageBox().value).toBe('Welcome {user}!');
    expect(editor()!.querySelector('[data-reply-source]')?.textContent).toContain('Your own text');
  });
});

// Stoney 2026-11-03: "a close is a history pop". The real router on the real history.
describe('Event responses page history', () => {
  const page = '/app/event-responses';
  const backLink = (): HTMLElement =>
    document.body.querySelector<HTMLElement>('[data-detail-back]')!;

  beforeEach(() => {
    window.history.replaceState(null, '', '/');
  });

  it('opens an event with one step and closes it by popping, then Back leaves the page', async () => {
    await open(page, createWebHistory(), '/home');
    const start = position();

    await click(rowOf('channel.raid'));
    expect(position()).toBe(start + 1);
    expect(router.currentRoute.value.fullPath).toBe(`${page}?event=channel.raid`);

    await click(backLink());
    expect(position()).toBe(start);
    expect(router.currentRoute.value.fullPath).toBe(page);
    expect(editor()).toBeNull();

    await pressBack();
    expect(router.currentRoute.value.fullPath).toBe('/home');
  });

  it('closes a pasted link by replacing, so Back leaves the page', async () => {
    await open(`${page}?event=channel.raid`, createWebHistory(), '/home');
    const start = position();

    await click(backLink());
    expect(position()).toBe(start);
    expect(router.currentRoute.value.fullPath).toBe(page);

    await pressBack();
    expect(router.currentRoute.value.fullPath).toBe('/home');
  });
});

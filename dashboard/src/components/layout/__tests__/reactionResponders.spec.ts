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

// S-REACTION-ALL step B: every responder that uses the shared reaction field offers Text, Random reply, Code
// and Actions. Each responder is mounted for real (its editor or dialog, the real ReplyModeField); only the
// HTTP client is replaced. The tests read the request body the responder really sends.
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref, type Component } from 'vue';

import { i18n } from '@/i18n';
import type { WireTarget } from '@/lib/bindingTarget';
import CommandEditor from '@/views/dashboard/commands/components/CommandEditor.vue';
import NewCommandDialog from '@/views/dashboard/commands/components/NewCommandDialog.vue';
import CommandsEn from '@/views/dashboard/commands/i18n/en.json';
import ChannelPointsEn from '@/views/dashboard/channel-points/i18n/en.json';
import EventResponsesEn from '@/views/dashboard/event-responses/i18n/en.json';
import ChatTriggerEditor from '@/views/dashboard/timers/components/ChatTriggerEditor.vue';
import NewChatTriggerDialog from '@/views/dashboard/timers/components/NewChatTriggerDialog.vue';
import NewTimerDialog from '@/views/dashboard/timers/components/NewTimerDialog.vue';
import TimerEditor from '@/views/dashboard/timers/components/TimerEditor.vue';
import TimersEn from '@/views/dashboard/timers/i18n/en.json';
import ShoutoutsEn from '@/views/dashboard/settings/shoutouts/i18n/en.json';
import ShoutoutsView from '@/views/dashboard/settings/shoutouts/ShoutoutsView.vue';
import RewardCreateDialog from '@/views/dashboard/channel-points/components/RewardCreateDialog.vue';
import RewardEditor from '@/views/dashboard/channel-points/components/RewardEditor.vue';
import EventResponseEditor from '@/views/dashboard/event-responses/components/EventResponseEditor.vue';

type Write = {
  method: string;
  path: string;
  body: Record<string, unknown>;
};
type Answer = { data?: unknown; response: { ok: boolean; status: number } };

const world = vi.hoisted(() => ({
  writes: [] as {
    method: string;
    path: string;
    body: Record<string, unknown>;
  }[],
  target: null as WireTarget | null,
  // A page that reports in a toast (shoutouts) puts its message here; the others show it in the form.
  toasts: [] as string[],
}));

vi.mock('vue-sonner', () => ({
  toast: {
    success: vi.fn<() => void>(),
    error: (message: string): void => {
      world.toasts.push(message);
    },
  },
}));

const shown = (): string => [document.body.textContent ?? '', ...world.toasts].join(' ');

const scripts = [
  {
    id: 'script-1',
    name: 'Lucky feather',
    description: '',
    isEnabled: true,
  },
  {
    id: 'script-2',
    name: 'Dice',
    description: '',
    isEnabled: true,
  },
];

// The audio action as the server lists it (PlaySoundAction.cs): the step catalog the Actions palette shows.
const playSound = {
  type: 'play_sound',
  category: { key: 'pipeline.category.sound' },
  description: { key: 'pipeline.play_sound.description' },
  fields: [],
};

function ok(data: unknown): Answer {
  return { data: { data }, response: { ok: true, status: 200 } };
}

function read(path: string): Answer {
  const base = '/api/v{version}/channels/{channelId}';
  const target = world.target;
  const answers = new Map<string, unknown>([
    ['/api/v{version}/code-scripts', scripts],
    [`${base}/pipelines/actions`, { actions: [playSound], conditions: [] }],
    [`${base}/timers/{id}`, timer(target)],
    [`${base}/timers`, [timer(target)]],
    [`${base}/event-responses/{eventType}`, eventResponse(target)],
    [`${base}/moderation/auto-shoutout`, { enabled: true }],
    [`${base}/moderation/shoutout-template`, { template: null, target }],
  ]);

  return ok(answers.get(path) ?? []);
}

function timer(target: WireTarget | null) {
  return {
    id: 't1',
    name: 'Hydrate',
    messages: [],
    intervalMinutes: 10,
    minChatActivity: 0,
    fireOnce: false,
    speakWithTts: false,
    isEnabled: true,
    replyDelivery: null,
    pipelineId: null,
    target,
  };
}

function command() {
  return {
    id: '01HZX0000000000000000000C1',
    name: 'hydrate',
    tier: 'template',
    minPermissionLevel: 'everyone',
    isEnabled: true,
    prefixMode: 'default',
    matchMode: 'prefix',
    cooldownSeconds: 0,
    userCooldownSeconds: 0,
    aliases: [],
    useCount: 0,
    createdAt: '2026-01-01T00:00:00Z',
    templateResponse: '',
    pipelineId: null,
    replyDelivery: null,
    target: null,
  };
}

function eventResponse(target: WireTarget | null) {
  return {
    eventType: 'channel.follow',
    isEnabled: true,
    followsPlatformDefault: false,
    responseType: target === null
      ? 'chat_message'
      : 'pipeline',
    message: '',
    speakWithTts: false,
    replyDelivery: null,
    pipelineId: null,
    target,
  };
}

function write(method: string, path: string, init?: { body?: Record<string, unknown> }): Answer {
  world.writes.push({
    method,
    path,
    body: init?.body ?? {},
  });

  const stored = path.endsWith('/pipelines') || path.endsWith('/pipelines/{id}');
  const pipeline = {
    id: 'new-1',
    name: 'x',
    graph: { steps: [] },
    inputs: [],
    triggerCount: 0,
  };

  // A pipeline answers with its graph; every other write answers with the new id only.
  return {
    data: {
      data: stored
        ? pipeline
        : { id: 'new-1' },
    },
    response: { ok: true, status: 200 },
  };
}

vi.mock('@/api/client', () => ({
  client: {
    use: (): undefined => undefined,
    GET: async (path: string): Promise<Answer> => read(path),
    POST: async (path: string, init?: { body?: Record<string, unknown> }): Promise<Answer> => write('POST', path, init),
    PUT: async (path: string, init?: { body?: Record<string, unknown> }): Promise<Answer> => write('PUT', path, init),
    PATCH: async (path: string, init?: { body?: Record<string, unknown> }): Promise<Answer> => write('PATCH', path, init),
    DELETE: async (path: string, init?: { body?: Record<string, unknown> }): Promise<Answer> => write('DELETE', path, init),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('chan-1') }),
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => true }),
}));

const randomWire = {
  kind: 2,
  id: '',
  actionType: 'send_random_message',
  params: { messages: ['One', 'Two'] },
} as const satisfies WireTarget;
const codeWire = {
  kind: 2,
  id: '',
  actionType: 'run_code',
  params: { code_script_id: 'script-2' },
} as const satisfies WireTarget;

const randomBody = {
  kind: 2,
  id: '',
  actionType: 'send_random_message',
  params: { messages: ['One', 'Two'] },
};
const codeBody = {
  kind: 2,
  id: '',
  actionType: 'run_code',
  params: { code_script_id: 'script-1' },
};

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

const buttons = (): HTMLButtonElement[] => [...document.body.querySelectorAll<HTMLButtonElement>('button')];
// The label of the reaction switch's selected choice, or nothing while none is marked.
const selectedChoice = (): string | undefined =>
  document.body.querySelector('[data-reply-mode] [data-segment][data-state="on"]')?.textContent?.trim();

const labeled = (label: string): HTMLButtonElement | undefined =>
  buttons().find((button): boolean => button.textContent?.trim() === label);

async function press(label: string): Promise<void> {
  await vi.waitFor(() => expect(labeled(label)).toBeDefined());
  labeled(label)!.click();
  await settle();
}

async function type(el: HTMLInputElement | HTMLTextAreaElement, value: string): Promise<void> {
  el.value = value;
  el.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

async function writeRandomReplies(): Promise<void> {
  await press('Edit replies');
  const inputs = (): HTMLTextAreaElement[] => [
    ...document.body.querySelectorAll<HTMLTextAreaElement>('[data-random-panel] [data-random-reply] textarea'),
  ];

  await type(inputs()[0]!, 'One');
  await press('Add a reply');
  await type(inputs()[1]!, 'Two');
  await press('Use these replies');
}

async function chooseScript(name: string): Promise<void> {
  const pointer = (type: string): PointerEvent =>
    new PointerEvent(type, {
      bubbles: true,
      button: 0,
      pointerType: 'mouse',
    });

  await vi.waitFor(() => expect(document.body.querySelector('[data-code-script-select]')).not.toBeNull());
  document.body.querySelector<HTMLElement>('[data-code-script-select]')!.dispatchEvent(pointer('pointerdown'));
  await settle();

  const option = [...document.body.querySelectorAll<HTMLElement>('[role="option"]')]
    .find((el): boolean => el.textContent?.includes(name) === true)!;

  option.dispatchEvent(pointer('pointerup'));
  option.click();
  await settle();
}

type Responder = {
  name: string;
  // A new-row dialog has no saved target to reopen.
  saved: boolean;
  open(target: WireTarget | null): Promise<void>;
  save(): Promise<void>;
  sent(): Record<string, unknown>;
  // Commands send their reaction as a tier plus a pipeline or script id, not as a target; the target-shaped
  // checks (random, code, reopen) do not apply to them.
  commandWire?: true;
};

// A bound pipeline on a screen that sends its id (reward, command) as the target wire the other screens send.
function pipelineWire(body: Record<string, unknown>): Record<string, unknown> {
  return typeof body.pipelineId === 'string' && body.pipelineId !== ''
    ? { kind: 1, id: body.pipelineId }
    : (body.target as Record<string, unknown>);
}

let mounted: VueWrapper | null = null;

function mountWith(component: Component, props: Record<string, unknown>): void {
  mounted = mount(component, {
    attachTo: document.body,
    props,
    global: {
      plugins: [i18n, createPinia(), [VueQueryPlugin, { queryClient: new QueryClient() }]],
    },
  });
}

async function clickSave(selector: string): Promise<void> {
  await vi.waitFor(() => expect(document.body.querySelector(selector)).not.toBeNull());
  document.body.querySelector<HTMLElement>(selector)!.click();
  await settle();
}

const dialogSubmit = '[data-slot="dialog-content"] form button[type="submit"]';

function lastWrite(method?: string): Write {
  const found = world.writes
    .filter((entry): boolean => method === undefined || entry.method === method)
    .at(-1);

  expect(found).toBeDefined();

  return found!;
}

const responders: Responder[] = [
  {
    name: 'CommandEditor',
    saved: true,
    commandWire: true,
    open: async () => {
      mountWith(CommandEditor, { row: command() });
      await settle();
    },
    save: () => clickSave('[data-editor-save]'),
    sent: () => pipelineWire(lastWrite('PUT').body),
  },
  {
    name: 'NewCommandDialog',
    saved: false,
    commandWire: true,
    open: async () => {
      mountWith(NewCommandDialog, { open: true });
      await settle();
      await type(document.body.querySelector<HTMLInputElement>('#new-command-name')!, 'hydrate');
    },
    save: () => clickSave(dialogSubmit),
    sent: () => pipelineWire(lastWrite('POST').body),
  },
  {
    name: 'TimerEditor',
    saved: true,
    open: async (target) => {
      world.target = target;
      mountWith(TimerEditor, { row: timer(target) });
      await settle();
    },
    save: () => clickSave('[data-editor-save]'),
    sent: () => lastWrite('PUT').body.target as Record<string, unknown>,
  },
  {
    name: 'NewTimerDialog',
    saved: false,
    open: async () => {
      mountWith(NewTimerDialog, { open: true });
      await settle();
      await type(document.body.querySelector<HTMLInputElement>('#new-timer-name')!, 'Hydrate');
    },
    save: () => clickSave(dialogSubmit),
    sent: () => lastWrite('POST').body.target as Record<string, unknown>,
  },
  {
    name: 'ChatTriggerEditor',
    saved: true,
    open: async (target) => {
      mountWith(ChatTriggerEditor, {
        row: {
          id: 'g1',
          pattern: 'hi',
          matchType: 'contains',
          caseSensitive: false,
          response: '',
          replyDelivery: null,
          pipelineId: null,
          cooldownSeconds: 0,
          minPermissionLevel: 'Everyone',
          isEnabled: true,
          target,
        },
      });

      await settle();
    },
    save: () => clickSave('[data-editor-save]'),
    sent: () => lastWrite('PATCH').body.target as Record<string, unknown>,
  },
  {
    name: 'NewChatTriggerDialog',
    saved: false,
    open: async () => {
      mountWith(NewChatTriggerDialog, { open: true });
      await settle();
      await type(document.body.querySelector<HTMLInputElement>('#new-trigger-pattern')!, 'hi');
    },
    save: () => clickSave(dialogSubmit),
    sent: () => lastWrite('POST').body.target as Record<string, unknown>,
  },
  {
    name: 'EventResponseEditor',
    saved: true,
    open: async (target) => {
      world.target = target;
      mountWith(EventResponseEditor, { row: eventResponse(target) });
      await settle();
    },
    save: () => clickSave('[data-editor-save]'),
    sent: () => lastWrite('PUT').body.target as Record<string, unknown>,
  },
  {
    name: 'RewardEditor',
    saved: true,
    open: async (target) => {
      mountWith(RewardEditor, {
        switchable: true,
        reward: {
          id: 'r1',
          title: 'Hydrate',
          prompt: '',
          response: '',
          cost: 100,
          backgroundColor: '#aabbcc',
          isEnabled: true,
          isPaused: false,
          isUserInputRequired: false,
          autoAccept: false,
          isManageable: true,
          replyDelivery: null,
          pipelineId: null,
          target,
        },
      });

      await settle();
    },
    save: () => clickSave('[data-editor-save]'),
    sent: () => pipelineWire(lastWrite('PATCH').body),
  },
  {
    name: 'RewardCreateDialog',
    saved: false,
    open: async () => {
      mountWith(RewardCreateDialog, { open: true });
      await settle();
      await type(document.body.querySelector<HTMLInputElement>('#reward-title')!, 'Hydrate');
    },
    save: () => clickSave(dialogSubmit),
    sent: () => lastWrite('POST').body.target as Record<string, unknown>,
  },
  {
    name: 'ShoutoutsView',
    saved: true,
    open: async (target) => {
      world.target = target;
      mountWith(ShoutoutsView, {});
      await settle();
    },
    save: () => clickSave('[data-action="save"]'),
    sent: () => lastWrite('PUT').body.target as Record<string, unknown>,
  },
];

beforeEach(() => {
  world.writes = [];
  world.target = null;
  world.toasts = [];
  setActivePinia(createPinia());

  for (const words of [TimersEn, EventResponsesEn, ChannelPointsEn, ShoutoutsEn, CommandsEn]) {
    i18n.global.mergeLocaleMessage('en', words);
  }

  Element.prototype.hasPointerCapture = (): boolean => false;
  Element.prototype.releasePointerCapture = (): void => undefined;
  Element.prototype.scrollIntoView = (): void => undefined;

  vi.stubGlobal('ResizeObserver', class {
    observe(): void {}
    unobserve(): void {}
    disconnect(): void {}
  });
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

describe.each(responders)('$name reaction options', (responder) => {
  it('offers Text, Random reply, Code and Actions in one switch', async () => {
    await responder.open(null);
    await vi.waitFor(() => expect(labeled('Random reply')).toBeDefined());

    // The first segmented control of the field is the reaction switch; a delivery switch may follow it.
    const reactionSwitch = document.body.querySelector('[data-reply-mode] [data-segmented]')!;
    const segments = [...reactionSwitch.querySelectorAll<HTMLElement>('[data-segment]')]
      .map((segment): string | undefined => segment.textContent?.trim());

    expect(segments).toEqual(['Text', 'Random reply', 'Code script', 'Actions']);
  });

  it.skipIf(responder.commandWire)('saves Random reply as a send_random_message action with the two lines', async () => {
    await responder.open(null);
    await press('Random reply');
    await writeRandomReplies();
    await responder.save();

    expect(responder.sent()).toEqual(randomBody);
  });

  it.skipIf(responder.commandWire)('saves Code as a run_code action with the chosen script', async () => {
    await responder.open(null);
    await press('Code script');
    await chooseScript('Lucky feather');
    await responder.save();

    expect(responder.sent()).toEqual(codeBody);
  });

  // An empty one would save an action that fails every time it runs.
  it.skipIf(responder.commandWire)('refuses a Random reply with no line, writes nothing and says why', async () => {
    await responder.open(null);
    await press('Random reply');
    await responder.save();

    expect(world.writes).toEqual([]);
    expect(shown()).toContain('Add at least one reply line to the random reply.');
  });

  it.skipIf(responder.commandWire)('refuses Code with no script, writes nothing and says why', async () => {
    await responder.open(null);
    await press('Code script');
    await responder.save();

    expect(world.writes).toEqual([]);
    expect(shown()).toContain('Choose the script this runs.');
  });

  // Issue 19: the audio action is an ordinary catalog action. The first palette pick makes a pipeline with
  // that one step and the responder saves a binding to it; a Random reply (above) is the positive control that
  // the saved reply paths still write their own targets.
  it('saves a play_sound action as a pipeline with that step and binds the responder to it', async () => {
    await responder.open(null);
    await press('Actions');
    await press('Add actions instead');
    await vi.waitFor(() => expect(document.body.querySelector('[data-palette-action="play_sound"]')).not.toBeNull());
    document.body.querySelector<HTMLElement>('[data-palette-action="play_sound"]')!.click();
    await settle();

    const created = world.writes.find((entry): boolean => entry.method === 'POST' && entry.path.endsWith('/pipelines'));

    expect(created?.body.graph).toMatchObject({ steps: [{ action: { type: 'play_sound' } }] });

    await responder.save();

    expect(responder.sent()).toEqual({ kind: 1, id: 'new-1' });
  });

  it.skipIf(responder.commandWire)('keeps the lines and the script when the person changes the type and back', async () => {
    await responder.open(null);
    await press('Random reply');
    await writeRandomReplies();
    await press('Code script');
    await chooseScript('Lucky feather');
    await press('Actions');
    await press('Random reply');

    expect(document.body.querySelector('[data-reply-random]')!.textContent).toContain('2 replies');

    await press('Code script');
    await responder.save();

    expect(responder.sent()).toEqual(codeBody);
  });

  it('drops the refusal once the person picks another reaction', async () => {
    await responder.open(null);
    await press('Random reply');
    await responder.save();
    await press('Actions');

    expect(document.body.textContent).not.toContain('Add at least one reply line to the random reply.');
  });
});

// A new-row dialog has no saved target, so only the responders that reopen a saved row take these.
describe.each(responders.filter((responder): boolean => responder.saved && responder.commandWire !== true))('$name saved reaction', (responder) => {
  it('reopens a saved random reply on Random reply with its lines', async () => {
    await responder.open(randomWire);
    await vi.waitFor(() => expect(document.body.querySelector('[data-reply-random]')).not.toBeNull());

    expect(document.body.querySelector('[data-reply-random]')!.textContent).toContain('2 replies');
    expect(document.body.querySelector('[data-reply-palette]')).toBeNull();

    // The switch marks its choice a render after the section shows, so wait for it as well.
    await vi.waitFor(() => expect(selectedChoice()).toBe('Random reply'));
  });

  it('reopens a saved code action on Code with its script', async () => {
    await responder.open(codeWire);
    await vi.waitFor(() => expect(document.body.querySelector('[data-code-script-select]')).not.toBeNull());

    expect(document.body.querySelector('[data-code-script-select]')!.textContent).toContain('Dice');

    await vi.waitFor(() => expect(selectedChoice()).toBe('Code script'));
  });
});

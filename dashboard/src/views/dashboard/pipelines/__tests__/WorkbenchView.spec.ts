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

import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import Sortable from 'sortablejs';
import { afterEach, beforeEach, describe, expect, it, onTestFinished, vi } from 'vitest';
import { computed, defineComponent, h, reactive, ref, type Ref } from 'vue';
import { createMemoryHistory, createRouter, createWebHistory, RouterView, type Router, type RouterHistory } from 'vue-router';

import type {
  Pipeline,
  PipelineBlastRadius,
  PipelineCatalog,
  PipelineOption,
  PipelineOptionList,
  PipelineStep,
  PipelineTestRun,
  PipelineInput,
} from '@/api/pipelines';
import { ApiError } from '@/api/errors';
import { BackHost, position, pressBack, settle, steps as layerSteps } from '@/__tests__/backHistory';
import { setWidth } from '@/__tests__/viewport';
import { i18n } from '@/i18n';
import schemaEn from '@/i18n/schema/en.json';

import en from '../i18n/en.json';
import WorkbenchView from '../WorkbenchView.vue';

function step(over: Partial<PipelineStep>): PipelineStep {
  return {
    id: null,
    parent_step_id: null,
    branch: null,
    block_kind: null,
    block_config: null,
    order: 0,
    action: { type: 'send_message', message: 'hi' },
    condition: null,
    continue_on_error: false,
    stop_on_match: false,
    ...over,
  };
}

// 1 if args.count > 2: yes -> 1.1 say hi, no -> nothing. 2 wait with no seconds set.
const steps: PipelineStep[] = [
  step({
    id: 'check',
    block_kind: 'if',
    action: { type: 'if' },
    condition: {
      type: 'comparison',
      operator: 'gt',
      left: '{args.count}',
      right: '2',
      negate: false,
    },
  }),
  step({
    id: 'hi',
    parent_step_id: 'check',
    branch: 'then',
    action: { type: 'send_message', message: 'hi there' },
  }),
  step({
    id: 'pause',
    order: 1,
    action: { type: 'wait' },
  }),
];

const pipeline = {
  id: 'p1',
  name: 'Roast',
  description: null,
  isEnabled: true,
  graph: { steps },
} as unknown as Pipeline;

const catalog = {
  actions: [
    {
      type: 'send_message',
      category: { key: 'pipeline.category.chat' },
      description: { key: 'pipeline.send_message.description' },
      fields: [
        {
          name: 'message',
          kind: 'text',
          required: true,
          repeatable: false,
          description: null,
          templated: false,
          declaresVariable: false,
        },
      ],
    },
    {
      type: 'speak',
      category: { key: 'pipeline.category.chat' },
      description: { key: 'pipeline.speak.description' },
      fields: [
        {
          name: 'text',
          kind: 'text',
          required: false,
          repeatable: false,
          description: null,
          templated: true,
          declaresVariable: false,
        },
        {
          name: 'voice',
          kind: 'voice',
          required: false,
          repeatable: false,
          description: null,
          templated: false,
          declaresVariable: false,
        },
        {
          name: 'channel_id',
          kind: 'discord_channel',
          required: true,
          repeatable: false,
          description: null,
          templated: false,
          declaresVariable: false,
        },
      ],
    },
    {
      type: 'run_pipeline',
      category: { key: 'pipeline.category.flow' },
      description: { key: 'pipeline.run_pipeline.description' },
      fields: [
        {
          name: 'args',
          kind: 'text',
          required: false,
          repeatable: true,
          description: null,
          templated: true,
          declaresVariable: false,
        },
        {
          name: 'named_args',
          kind: 'key_value_map',
          required: false,
          repeatable: false,
          description: null,
          templated: true,
          declaresVariable: false,
        },
      ],
    },
    {
      type: 'wait',
      category: { key: 'pipeline.category.flow' },
      description: { key: 'pipeline.wait.description' },
      fields: [
        {
          name: 'seconds',
          kind: 'number',
          required: true,
          repeatable: false,
          description: null,
          templated: false,
          declaresVariable: false,
        },
      ],
    },
  ],
  conditions: [],
} as unknown as PipelineCatalog;

const radius = {
  commandCount: 1,
  commandNames: ['roast'],
  chatTriggerCount: 0,
  chatTriggerPatterns: [],
  timerCount: 0,
  timerNames: [],
  eventResponseCount: 0,
  eventResponseEventTypes: [],
} as PipelineBlastRadius;

function query<T>(data: T) {
  return {
    data: ref(data) as Ref<T>,
    error: ref(null),
    isPending: ref(false),
    isError: ref(false),
    refetch: vi.fn<() => void>(),
  } as const satisfies {
    data: Ref<T>;
    error: Ref<null>;
    isPending: Ref<boolean>;
    isError: Ref<boolean>;
    refetch: () => void;
  };
}

const held = ref<string[]>([]);

type SaveChange = {
  id: string;
  graph?: { steps: PipelineStep[] };
  isEnabled?: boolean;
  inputs?: PipelineInput[];
};

const save = vi.hoisted(() => ({
  mutateAsync: vi.fn<(change: SaveChange) => Promise<unknown>>(),
  mutate: vi.fn<(change: SaveChange, options: { onSuccess: () => void }) => void>(),
}));

const removing = vi.hoisted(() => ({
  mutateAsync: vi.fn<(id: string) => Promise<void>>(),
}));

type TestRunAsk = {
  id: string;
  variables: Record<string, string>;
  graph?: { steps: PipelineStep[] };
  step?: PipelineStep['action'];
  mode?: 'dry' | 'live';
  inputs?: Record<string, unknown>;
  inputDefinitions?: PipelineInput[];
};

const testing = vi.hoisted(() => ({
  mutateAsync: vi.fn<(ask: TestRunAsk) => Promise<PipelineTestRun>>(),
}));

// The check said yes, so "hi" ran inside its lane; the wait step after it was never reached.
const ran = {
  success: true,
  durationMs: 12,
  hostCallCount: 0,
  capturedEffects: [],
  chatOutput: ['hi there'],
  log: [],
  timeline: [],
  trace: [
    {
      stepId: 'check',
      stepType: 'if',
      branch: 'then',
      variableChanges: [],
    },
    {
      stepId: 'hi',
      stepType: 'send_message',
      variableChanges: [],
      output: 'Would say: hi there',
    },
  ],
} as unknown as PipelineTestRun;

vi.mock('@/api/pipelines', async (original) => ({
  ...(await original<typeof import('@/api/pipelines')>()),
  usePipeline: () => query(pipeline),
  usePipelineCatalog: () => query(catalog),
  useBlastRadius: () => query(radius),
  useSavePipeline: () => ({
    mutateAsync: save.mutateAsync,
    mutate: save.mutate,
    isPending: ref(false),
  }),
  useDeletePipeline: () => ({ mutateAsync: removing.mutateAsync, isPending: ref(false) }),
  useTestRunPipeline: () => ({ mutateAsync: testing.mutateAsync, isPending: ref(false) }),
  usePipelineOptions: (_channel: unknown, kind: () => string, search: Ref<string>) => ({
    ...query(null),
    data: computed(() =>
      kind() === 'voice'
        ? botSearch(search.value)
        : discordDown),
    isFetching: ref(false),
  }),
  // The bot finds the one item a saved value names, also beyond its first page.
  usePipelineOption: (_channel: unknown, kind: () => string, value: () => string | null) => ({
    ...query(null),
    data: computed(() =>
      kind() === 'voice'
        ? (botSearch('')
            .items.concat(ava)
            .find((option) => option.value === value()) ?? null)
        : null,
    ),
  }),
}));

// The bot lists its first page and searches the rest: Ava is only on a later page.
function botSearch(search: string) {
  const term = search.toLowerCase();

  if (term === '')
    return voices;

  const items = [...voices.items, ava].filter((option) =>
    option.label.toLowerCase().includes(term),
  );

  return {
    ...voices,
    items,
    totalCount: items.length,
  } as const satisfies PipelineOptionList;
}

const voices: PipelineOptionList = {
  sourceAvailable: true,
  items: [
    {
      value: 'guy',
      label: 'Guy',
      secondaryText: 'en-US',
      state: 0,
    },
    {
      value: 'jenny',
      label: 'Jenny',
      reason: 'Needs the voice pack',
      state: 1,
    },
  ],
  totalCount: 2,
};
const ava: PipelineOption = {
  value: 'ava',
  label: 'Ava',
  state: 0,
};
const discordDown: PipelineOptionList = {
  sourceAvailable: false,
  unavailableReason: 'Discord is not connected.',
  items: [],
  totalCount: 0,
};

// Two stored runs of p1, newest first; the failed one logs its steps out of order, as the bot may send them.
const stored = vi.hoisted(() => ({
  asked: [] as (string | null)[],
  runs: [
    {
      id: 7,
      pipelineId: 'p1',
      triggerKind: 'pipeline',
      status: 'failed',
      hostCallCount: 2,
      durationMs: 1250,
      errorMessage: 'Twitch refused the message',
      startedAt: '2026-10-14T09:58:00Z',
      completedAt: '2026-10-14T09:58:01Z',
    },
    {
      id: 6,
      pipelineId: 'p1',
      triggerKind: 'test_run',
      status: 'completed',
      hostCallCount: 1,
      durationMs: 340,
      errorMessage: null,
      startedAt: '2026-10-13T10:00:00Z',
      completedAt: '2026-10-13T10:00:00Z',
    },
  ],
  steps: [
    {
      stepIndex: 1,
      actionType: 'send_message',
      succeeded: false,
      durationMs: 900,
      errorMessage: 'Twitch refused the message',
    },
    {
      stepIndex: 0,
      actionType: 'wait',
      succeeded: true,
      durationMs: 300,
      errorMessage: null,
    },
  ],
}));

vi.mock('@/api/pipelineRuns', () => ({
  usePipelineRuns: (_channel: unknown, pipelineId: () => string | null) => {
    stored.asked.push(pipelineId());

    return {
      data: ref({
        pages: [
          {
            runs: stored.runs,
            hasMore: false,
            nextPage: null,
          },
        ],
      }),
      error: ref(null),
      isPending: ref(false),
      isError: ref(false),
      hasNextPage: ref(false),
      isFetchingNextPage: ref(false),
      refetch: vi.fn<() => void>(),
      fetchNextPage: vi.fn<() => void>(),
    };
  },
  usePipelineRun: (_channel: unknown, id: () => string | null) => ({
    data: computed(() =>
      id() === '7'
        ? { ...stored.runs[0], stepLogs: stored.steps }
        : undefined,
    ),
    error: ref(null),
    isPending: ref(false),
    isError: ref(false),
  }),
}));

type ToastOptions = { action?: { label: string; onClick: () => void } };

const sonner = vi.hoisted(() => ({
  success: vi.fn<(message: string, options?: ToastOptions) => void>(),
  error: vi.fn<(message: string) => void>(),
}));

vi.mock('vue-sonner', () => ({ toast: Object.assign(vi.fn(), sonner) }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: computed(() => true),
    can: (key: string) => held.value.includes(key),
  }),
}));

// A template field asks the bot for its helpers; the workbench tests do not type helpers.
vi.mock('@/api/templates', () => ({
  useTemplateHelpers: () => ({ data: ref([]) }),
}));

// It also asks for the channel's pick lists, to offer them as helpers.
vi.mock('@/api/pickLists', () => ({
  useAllPickLists: () => ({ data: ref([]) }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  pipeline.inputs = [];
  i18n.global.mergeLocaleMessage('en', en);
  i18n.global.mergeLocaleMessage('en', schemaEn);
  held.value = ['pipelines:read', 'pipelines:write'];
  save.mutateAsync.mockReset();
  save.mutateAsync.mockResolvedValue({});
  save.mutate.mockReset();
  removing.mutateAsync.mockReset();
  removing.mutateAsync.mockResolvedValue();
  testing.mutateAsync.mockReset();
  testing.mutateAsync.mockResolvedValue(ran);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

let router: Router;

// The back watcher beside the routed page, as the app shell runs it.
const BackedRouterView = defineComponent({ render: () => h(BackHost, () =>
  h(RouterView)) });

async function open(
  url = '/app/pipelines/p1',
  history: RouterHistory = createMemoryHistory(),
  before?: string,
): Promise<void> {
  const blank = { template: '<div />' };

  router = createRouter({
    history,
    routes: [
      {
        path: '/app/pipelines',
        name: 'dashboard-pipelines',
        component: blank,
      },
      {
        path: '/app/pipelines/:id',
        name: 'dashboard-pipeline',
        component: WorkbenchView,
      },
      { path: '/home', component: blank },
    ],
  });

  if (before) {
    await router.push(before);
  }

  await router.push(url);

  // Routed as in the app: the leave guard only binds inside a RouterView.
  mounted = mount(before
    ? BackedRouterView
    : RouterView, { attachTo: document.body, global: { plugins: [i18n, router] } });

  await flushPromises();
}

const cards = (): HTMLElement[] => [...document.body.querySelectorAll<HTMLElement>('[data-step]')];
const card = (id: string): HTMLElement =>
  document.body.querySelector<HTMLElement>(`[data-step-id="${id}"]`)!;
const fieldInput = (name: string): HTMLInputElement =>
  document.body.querySelector<HTMLInputElement>(
    `[data-step-field="${name}"] input, [data-step-field="${name}"] textarea`,
  )!;
const titleOf = (id: string): string | undefined =>
  card(id).querySelector('[data-step-title]')?.textContent?.trim();

describe('the workbench canvas', () => {
  it('numbers the steps as the engine walks them, with the check lanes inside', async () => {
    await open();

    expect(cards().map((item) => item.dataset.stepNumber)).toEqual(['1', '1.1', '2']);
    expect(titleOf('check')).toBe('If, otherwise');
    expect(titleOf('hi')).toBe('Send message');

    const lanes = [...card('check').querySelectorAll<HTMLElement>('[data-step-lane]')];

    expect(lanes.map((lane) => lane.dataset.laneKind)).toEqual(['yes', 'no']);
    expect(lanes[0]?.querySelector('[data-step-id="hi"]')).not.toBeNull();
    expect(lanes[1]?.textContent).toContain('Nothing extra. Goes on to the next step.');
  });

  it('says what starts the pipeline from its blast radius', async () => {
    await open();

    expect(document.body.querySelector('[data-workbench-start]')?.textContent).toContain(
      'someone types !roast',
    );
  });

  it('writes the check rule in plain words', async () => {
    await open();

    expect(card('check').querySelector('[data-step-condition]')?.textContent?.trim()).toBe(
      'Only if {args.count} is more than 2',
    );
  });

  it('offers a way back to the pipelines list', async () => {
    await open();
    const back = document.body.querySelector<HTMLButtonElement>('[data-slot="back-link"]');

    expect(back?.textContent).toContain('Back to the list');
    back!.click();
    await flushPromises();

    expect(router.currentRoute.value.name).toBe('dashboard-pipelines');
  });

  it('marks a step whose required field is empty as not set up', async () => {
    await open();

    expect(card('pause').querySelector('[data-step-missing]')?.textContent?.trim()).toBe(
      'Not set up yet: Seconds is empty.',
    );

    expect(card('hi').querySelector('[data-step-missing]')).toBeNull();
  });
});

describe('the palette beside an open step', () => {
  const saved = window.matchMedia;

  afterEach(() => {
    window.matchMedia = saved;
  });

  it('gives the steps the room when a laptop shows the details: the palette waits in its drawer', async () => {
    setWidth(1400);
    await open('/app/pipelines/p1?step=hi');

    expect(document.body.querySelector('[data-step-inspector]')).not.toBeNull();
    expect(document.body.querySelector('[data-step-palette]')).toBeNull();
  });

  // The columns in the row, left to right: what each one is, so a moved or resized step list shows as a change.
  const columns = (): string[] =>
    [...document.body.querySelectorAll<HTMLElement>('[data-page-body] > *')].map((column) => {
      if (column.querySelector('[data-step-palette]'))
        return 'palette';

      if (column.hasAttribute('data-step-inspector-empty'))
        return 'details';

      if (column.querySelector('[data-step-inspector]'))
        return 'details';

      return column.querySelector('[data-workbench-canvas]')
        ? 'steps'
        : column.tagName;
    });

  it.each([1400, 1700])('keeps the steps in place when a step opens at %ipx', async (width: number) => {
    setWidth(width);
    await open();
    const before = columns();

    await press('[data-step-id="hi"] button');

    expect(document.body.querySelector('[data-step-inspector]')).not.toBeNull();
    expect(columns()).toEqual(before);
    expect(before).toContain('details');
  });

  it('keeps the palette in its drawer on a laptop, so the steps keep their width', async () => {
    setWidth(1400);
    await open();

    expect(document.body.querySelector('[data-step-palette]')).toBeNull();
  });

  it('keeps the palette beside the details on a window wide enough for three columns', async () => {
    setWidth(1700);
    await open('/app/pipelines/p1?step=hi');

    expect(document.body.querySelector('[data-step-inspector]')).not.toBeNull();
    expect(document.body.querySelector('[data-step-palette]')).not.toBeNull();
  });
});

describe('the step inspector', () => {
  it('shows the picked step with its saved values and the field help', async () => {
    await open();
    card('hi').querySelector<HTMLButtonElement>('button')!.click();
    await flushPromises();

    const inspector = document.body.querySelector<HTMLElement>('[data-step-inspector]')!;

    expect(inspector.textContent).toContain('Step 1.1');
    expect(fieldInput('message').value).toBe('hi there');
    expect(card('hi').querySelector('button')?.getAttribute('aria-pressed')).toBe('true');
  });

  it('opens a step the bot saved without an id, as it saves every plain step', async () => {
    const saved = steps.map((item) => ({ ...item }));

    steps.splice(0, steps.length, step({ action: { type: 'send_message', message: 'no id' } }));
    await open();
    cards()[0]!.querySelector<HTMLButtonElement>('button')!.click();
    await flushPromises();
    steps.splice(0, steps.length, ...saved);

    expect(fieldInput('message').value).toBe('no id');
  });

  it('opens the step named in the address, and keeps the address on the open step', async () => {
    await open('/app/pipelines/p1?step=hi');

    expect(document.body.querySelector('[data-step-inspector]')).not.toBeNull();
    expect(fieldInput('message').value).toBe('hi there');
    expect(router.currentRoute.value.query.step).toBe('hi');

    card('hi').querySelector<HTMLButtonElement>('button')!.click();
    await flushPromises();

    expect(router.currentRoute.value.query.step).toBeUndefined();
  });

  it('opens no step when the address names one the pipeline does not have', async () => {
    await open('/app/pipelines/p1?step=gone');

    expect(document.body.querySelector('[data-step-inspector]')).toBeNull();
  });

  it('closes when the person picks the same step again', async () => {
    await open();
    card('hi').querySelector<HTMLButtonElement>('button')!.click();
    await flushPromises();
    card('hi').querySelector<HTMLButtonElement>('button')!.click();
    await flushPromises();

    expect(document.body.querySelector('[data-step-inspector]')).toBeNull();
  });
});

// Stoney 2026-11-03: "a close is a history pop". The open step is a pane in the address and its drawer a layer:
// one step. The real router and history, with the real back watcher.
describe.each([
  ['a drawer on a phone', 412],
  ['a panel beside the steps on a laptop', 1400],
])('the open step in history as %s', (_label, width) => {
  const page = '/app/pipelines/p1';
  const saved = window.matchMedia;

  beforeEach(() => {
    window.history.replaceState(null, '', '/');
    setWidth(width);
  });

  afterEach(() => {
    window.matchMedia = saved;
  });

  it('opens by one pushed step, and one Back closes it before the next leaves the page', async () => {
    await open(page, createWebHistory(), '/home');
    const start = position();

    card('hi').querySelector<HTMLButtonElement>('button')!.click();
    await settle();
    expect(document.body.querySelector('[data-step-inspector]')).not.toBeNull();
    expect(router.currentRoute.value.fullPath).toBe(`${page}?step=hi`);
    expect(position()).toBe(start + 1);
    expect(layerSteps()).toBe(1);

    await pressBack();
    expect(document.body.querySelector('[data-step-inspector]')).toBeNull();
    expect(position()).toBe(start);
    expect(router.currentRoute.value.fullPath).toBe(page);

    await pressBack();
    expect(router.currentRoute.value.fullPath).toBe('/home');
  });

  it('closes by picking the same step again with a pop, not a new step', async () => {
    await open(page, createWebHistory(), '/home');
    const start = position();

    card('hi').querySelector<HTMLButtonElement>('button')!.click();
    await settle();
    card('hi').querySelector<HTMLButtonElement>('button')!.click();
    await settle();
    expect(document.body.querySelector('[data-step-inspector]')).toBeNull();
    expect(position()).toBe(start);
    expect(layerSteps()).toBe(0);
    expect(router.currentRoute.value.fullPath).toBe(page);
  });

  it('closes a pasted link by replacing, so Back leaves the page', async () => {
    await open(`${page}?step=hi`, createWebHistory(), '/home');

    card('hi').querySelector<HTMLButtonElement>('button')!.click();
    await settle();
    expect(document.body.querySelector('[data-step-inspector]')).toBeNull();
    expect(router.currentRoute.value.fullPath).toBe(page);

    await pressBack();
    expect(router.currentRoute.value.fullPath).toBe('/home');
  });

  it('closes the step when Runs opens beside it, and leaves one entry for the page', async () => {
    await open(page, createWebHistory(), '/home');

    card('hi').querySelector<HTMLButtonElement>('button')!.click();
    await settle();
    document.body.querySelector<HTMLElement>('[data-workbench-runs]')!.click();
    await settle();
    expect(router.currentRoute.value.query.step).toBeUndefined();
    expect(router.currentRoute.value.query.view).toBe('runs');
    expect(document.body.querySelector('[data-step-inspector]')).toBeNull();
  });
});

async function press(selector: string): Promise<void> {
  document.body.querySelector<HTMLButtonElement>(selector)!.click();
  await flushPromises();
}

// Types into a field and leaves it, as a person does.
async function type(name: string, value: string): Promise<void> {
  const input = fieldInput(name);

  input.value = value;
  input.dispatchEvent(new Event('input'));
  input.dispatchEvent(new Event('change'));
  await flushPromises();
}

// Types into one input found by selector and leaves it.
async function typeInto(selector: string, value: string): Promise<void> {
  const input = document.body.querySelector<HTMLInputElement>(selector)!;

  input.value = value;
  input.dispatchEvent(new Event('input'));
  input.dispatchEvent(new Event('change'));
  await flushPromises();
}

// Focus leaving a template field hands its typed text over.
async function leave(selector: string): Promise<void> {
  const field = document.body.querySelector(selector)!;

  field.dispatchEvent(new FocusEvent('focusout', {
    bubbles: true,
    relatedTarget: null,
  }));

  await flushPromises();
}

// Searches in the open picker and waits past its pause, so the bot is asked.
async function find(text: string): Promise<void> {
  const search = document.body.querySelector<HTMLInputElement>(
    '[data-slot="popover-content"] input',
  )!;

  search.value = text;
  search.dispatchEvent(new Event('input'));

  await new Promise<void>((done: () => void) => setTimeout(done, 300));

  await flushPromises();
}

const saveButton = (): HTMLButtonElement =>
  document.body.querySelector<HTMLButtonElement>('[data-workbench-save]')!;
const numbers = (): (string | undefined)[] =>
  cards().map((item) => item.dataset.stepNumber);

describe('changing the steps', () => {
  // Owner 2026-11-19: Save stays in view (the fixed page header) and is primary only while a change waits.
  it('keeps Save in the fixed header and turns it primary only while a change waits', async () => {
    await open();
    expect(saveButton().dataset.variant).toBe('outline');
    expect(saveButton().closest('header')).not.toBeNull();
    expect(saveButton().textContent?.trim()).toBe('Save changes');
    expect(document.body.querySelector('header [data-unsaved]')?.textContent).toBe('');

    await press('[data-input-add]');

    expect(saveButton().dataset.variant).toBe('default');

    expect(document.body.querySelector('header [data-unsaved]')?.textContent).toBe(
      'Unsaved changes',
    );
  });

  it('saves a declared input with its type and description', async () => {
    await open();
    await press('[data-input-add]');
    await typeInto('[data-input-name]', 'greeting');
    await typeInto('[data-input-description]', 'Words to say');
    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[0]?.[0].inputs).toEqual([
      {
        name: 'greeting',
        type: 'text',
        required: true,
        defaultValue: null,
        description: 'Words to say',
      },
    ]);
  });

  it('passes a declared twelve-block list into a test run', async () => {
    pipeline.inputs = [{
      name: 'blocks',
      type: 'list',
      required: true,
      defaultValue: null,
      description: 'Speech blocks',
    }];

    await open();
    await press('[data-workbench-test]');
    expect(testing.mutateAsync).not.toHaveBeenCalled();
    const blocks = Array.from({ length: 12 }, (_, index) => ({ text: `block ${index + 1}` }));

    await typeInto('[data-run-input-name="blocks"]', JSON.stringify(blocks));
    await press('[data-run-input-dialog] [data-form-action]');

    expect(testing.mutateAsync.mock.calls[0]?.[0].inputs?.blocks).toEqual(blocks);
  });

  it('tests a new input declaration before the pipeline is saved', async () => {
    await open();
    await press('[data-input-add]');
    await typeInto('[data-input-name]', 'greeting');
    await press('[data-workbench-test]');
    await typeInto('[data-run-input-name="greeting"]', 'hello');
    await press('[data-run-input-dialog] [data-form-action]');

    expect(testing.mutateAsync.mock.calls[0]?.[0].inputs).toEqual({ greeting: 'hello' });

    expect(testing.mutateAsync.mock.calls[0]?.[0].inputDefinitions).toEqual([
      {
        name: 'greeting',
        type: 'text',
        required: true,
        defaultValue: null,
        description: '',
      },
    ]);
  });

  it('has nothing to undo right after the pipeline loads', async () => {
    await open();

    expect(document.body.querySelector<HTMLButtonElement>('[data-workbench-undo]')?.disabled).toBe(
      true,
    );

    await press('[data-step-id="pause"] button');
    await press('[data-step-remove]');
    await press('[data-workbench-undo]');

    expect(document.body.querySelector<HTMLButtonElement>('[data-workbench-undo]')?.disabled).toBe(
      true,
    );

    expect(numbers()).toEqual(['1', '1.1', '2']);
  });

  it('removes the picked step and brings it back on Undo', async () => {
    await open();
    await press('[data-step-id="pause"] button');
    await press('[data-step-remove]');

    expect(document.body.querySelector('[data-step-id="pause"]')).toBeNull();
    expect(document.body.querySelector('[data-step-inspector]')).toBeNull();

    await press('[data-workbench-undo]');

    expect(numbers()).toEqual(['1', '1.1', '2']);
  });

  it('offers Undo in the removed toast, and its button brings the step back', async () => {
    sonner.success.mockClear();
    await open();
    await press('[data-step-id="pause"] button');
    await press('[data-step-remove]');

    expect(document.body.querySelector('[data-step-id="pause"]')).toBeNull();
    expect(sonner.success).toHaveBeenCalledTimes(1);

    const options = sonner.success.mock.calls[0]?.[1];

    expect(options?.action?.label).toBe('Undo');

    options?.action?.onClick();
    await flushPromises();

    expect(numbers()).toEqual(['1', '1.1', '2']);
  });

  it('duplicates the picked step right after it, inside its lane', async () => {
    await open();
    await press('[data-step-id="hi"] button');
    await press('[data-step-duplicate]');

    expect(numbers()).toEqual(['1', '1.1', '1.2', '2']);
  });

  it('saves the changed steps as the whole graph, and only once something changed', async () => {
    await open();

    expect(saveButton().disabled).toBe(true);

    await press('[data-step-id="pause"] button');
    await press('[data-step-remove]');
    await press('[data-workbench-save]');

    const sent = save.mutateAsync.mock.calls[0]?.[0];

    expect(sent?.id).toBe('p1');

    expect(sent?.graph?.steps.map((item: PipelineStep) => item.id)).toEqual(['check', 'hi']);
  });

  it('holds the way out while changes are unsaved, until the person leaves without them', async () => {
    await open();
    await press('[data-step-id="pause"] button');
    await press('[data-step-remove]');
    await router.push('/app/pipelines');
    await flushPromises();

    expect(router.currentRoute.value.fullPath).toBe('/app/pipelines/p1');

    const leave = [...document.body.querySelectorAll<HTMLButtonElement>('button')].find(
      (button) => button.textContent?.trim() === 'Leave without saving',
    );

    leave!.click();
    await flushPromises();

    expect(router.currentRoute.value.fullPath).toBe('/app/pipelines');
  });

  it('adds a picked action from the palette at the end and opens it to set it up', async () => {
    await open();
    await press('[data-workbench-add]');

    const item = document.body.querySelector<HTMLElement>('[data-palette-action="wait"]')!;

    item.click();
    await flushPromises();

    expect(numbers()).toEqual(['1', '1.1', '2', '3']);

    const inspector = document.body.querySelector<HTMLElement>('[data-step-inspector]')!;

    expect(inspector.textContent).toContain('Step 3');
    expect(inspector.textContent).toContain('Wait');
    expect(saveButton().disabled).toBe(false);
  });

  it('adds a check from the palette with the lanes it needs', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-block="random_branch"]');

    const added = cards().at(-1)!;

    expect(added.dataset.stepNumber).toBe('3');

    expect(
      [...added.querySelectorAll<HTMLElement>('[data-step-lane]')].map(
        (lane) => lane.dataset.laneKind,
      ),
    ).toEqual(['path', 'path']);
  });

  it('adds a path to a random check and removes one, and one undo takes each back', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-block="random_branch"]');

    const paths = (): string[] =>
      [...cards().at(-1)!.querySelectorAll<HTMLElement>('[data-step-lane]')].map(
        (lane) => lane.querySelector('span span')?.textContent ?? '',
      );

    expect(paths()).toEqual(['Path A, 50%', 'Path B, 50%']);

    await press('[data-path-add]');

    expect(paths()).toEqual(['Path A, 34%', 'Path B, 33%', 'Path C, 33%']);

    await press('[data-workbench-undo]');

    expect(paths()).toEqual(['Path A, 50%', 'Path B, 50%']);

    await press('[data-path-remove]');

    expect(paths()).toEqual(['Path A, 100%']);

    await press('[data-workbench-undo]');

    expect(paths()).toEqual(['Path A, 50%', 'Path B, 50%']);
  });

  it('refuses to save a new check with no rules and jumps to its card', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-block="if"]');
    await press('[data-step-id="hi"] button');
    await press('[data-workbench-save]');

    expect(save.mutateAsync).not.toHaveBeenCalled();

    expect(document.body.querySelector('[data-step-inspector] [data-check-empty]')).not.toBeNull();

    expect(sonner.error).toHaveBeenCalledWith(en.dashboard.pipelines.workbench.check.emptyOnSave);
  });

  it('adds a step into the lane the person picked, and says where it goes', async () => {
    await open();
    await press('[data-step-id="check"] [data-lane-kind="no"] [data-lane-add]');

    expect(document.body.querySelector('[data-palette-target]')?.textContent?.trim()).toBe(
      'Adds to No of step 1',
    );

    await press('[data-palette-action="wait"]');

    const lanes = [...card('check').querySelectorAll<HTMLElement>('[data-step-lane]')];
    const added = lanes[1]?.querySelector<HTMLElement>('[data-step]');

    expect(added?.dataset.stepNumber).toBe('1.1');
    expect(added?.querySelector('[data-step-title]')?.textContent?.trim()).toBe('Wait');
    expect(numbers()).toEqual(['1', '1.1', '1.1', '2']);
  });

  it('adds at the end again once the person lets go of the lane', async () => {
    await open();
    await press('[data-step-id="check"] [data-lane-kind="no"] [data-lane-add]');
    await press('[data-palette-target] button');

    expect(document.body.querySelector('[data-palette-target]')).toBeNull();

    await press('[data-palette-action="wait"]');

    expect(numbers()).toEqual(['1', '1.1', '2', '3']);
  });

  it('groups the palette actions under their category words', async () => {
    await open();
    await press('[data-workbench-add]');

    const groups = [...document.body.querySelectorAll<HTMLElement>('[data-palette-group]')].map(
      (group) => group.dataset.paletteGroup,
    );

    expect(groups).toEqual(['blocks', 'pipeline.category.chat', 'pipeline.category.flow']);
  });

  it('changes a setting once the person leaves the field, and Undo brings the old value back', async () => {
    await open();
    await press('[data-step-id="pause"] button');
    await type('seconds', '5');

    expect(card('pause').querySelector('[data-step-missing]')).toBeNull();
    expect(saveButton().disabled).toBe(false);

    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[0]?.[0].graph?.steps[2]?.action).toEqual({
      type: 'wait',
      seconds: 5,
    });

    await press('[data-workbench-undo]');

    expect(fieldInput('seconds').value).toBe('');
    expect(card('pause').querySelector('[data-step-missing]')).not.toBeNull();
  });

  it('drops a setting the person empties', async () => {
    await open();
    await press('[data-step-id="hi"] button');
    await type('message', '  ');
    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[0]?.[0].graph?.steps[1]?.action).toEqual({
      type: 'send_message',
    });
  });

  it('lets a step keep the pipeline going when it fails', async () => {
    await open();
    await press('[data-step-id="hi"] button');
    await press('[data-step-field="continue_on_error"] button[role="switch"]');
    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[0]?.[0].graph?.steps[1]?.continue_on_error).toBe(true);
  });

  it('locks stop-on-match with a reason until the step has a condition', async () => {
    await open();
    await press('[data-step-id="hi"] button');

    const toggle = document.body.querySelector<HTMLButtonElement>(
      '[data-step-field="stop_on_match"] button[role="switch"]',
    )!;

    expect(toggle.disabled).toBe(true);
    expect(toggle.getAttribute('aria-checked')).toBe('false');

    expect(document.body.querySelector('[data-step-field="stop_on_match"]')?.textContent).toContain(
      en.dashboard.pipelines.workbench.inspector.stopOnMatchNeedsCondition,
    );

    toggle.click();
    await flushPromises();

    expect(toggle.getAttribute('aria-checked')).toBe('false');

    expect(document.body.querySelector('[data-workbench-save]')?.hasAttribute('disabled')).toBe(
      true,
    );
  });

  it('saves stop-on-match on a step that has a condition', async () => {
    const kept = pipeline.graph;

    pipeline.graph = { steps: [{ ...steps[2]!, condition: steps[0]!.condition }] };

    onTestFinished(() => {
      pipeline.graph = kept;
    });

    await open();
    await press('[data-step-id="pause"] button');

    const toggle = document.body.querySelector<HTMLButtonElement>(
      '[data-step-field="stop_on_match"] button[role="switch"]',
    )!;

    expect(toggle.disabled).toBe(false);
    expect(toggle.getAttribute('aria-checked')).toBe('false');

    toggle.click();
    await flushPromises();
    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[0]?.[0].graph?.steps[0]?.stop_on_match).toBe(true);

    expect(save.mutateAsync.mock.calls[0]?.[0].graph?.steps[0]?.condition).toMatchObject({
      operator: 'gt',
    });
  });

  it('gives a new repeat its own settings, starting at once', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-block="loop"]');

    const names = [...document.body.querySelectorAll<HTMLElement>('[data-step-field]')].map(
      (item) => item.dataset.stepField,
    );

    expect(names).toEqual([
      'mode',
      'count',
      'max_iterations',
      'max_loop_runtime_seconds',
    ]);

    expect(fieldInput('count').value).toBe('1');

    await type('count', '3');
    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[0]?.[0].graph?.steps[3]?.block_config).toEqual({
      mode: 'repeat',
      count: 3,
    });
  });

  it('builds a list setting item by item, keeps a JSON object whole, and removes one item', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-action="run_pipeline"]');
    await press('[data-step-field="args"] [data-list-add]');
    await press('[data-step-field="args"] [data-list-add]');
    await press('[data-step-field="args"] [data-list-add]');
    await typeInto('[data-step-field="args"] [data-list-item]:nth-child(1) textarea', '{user}');
    await leave('[data-step-field="args"] [data-list-item]:nth-child(1) textarea');
    await typeInto('[data-step-field="args"] [data-list-item]:nth-child(3) textarea', '{"level": 2}');
    await leave('[data-step-field="args"] [data-list-item]:nth-child(3) textarea');
    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[0]?.[0].graph?.steps[3]?.action).toEqual({
      type: 'run_pipeline',
      args: ['{user}', { level: 2 }],
    });

    await press('[data-step-field="args"] [data-list-remove]');
    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[1]?.[0].graph?.steps[3]?.action).toEqual({
      type: 'run_pipeline',
      args: [{ level: 2 }],
    });
  });

  it('saves names with values, and holds a name used twice until it is changed', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-action="run_pipeline"]');
    await press('[data-step-field="named_args"] [data-map-add]');
    await typeInto('[data-map-row]:nth-child(1) [data-map-value]', '{user}');
    await typeInto('[data-map-row]:nth-child(1) [data-map-name]', 'who');
    await press('[data-step-field="named_args"] [data-map-add]');
    await typeInto('[data-map-row]:nth-child(2) [data-map-name]', 'who');

    expect(document.body.querySelector('[data-map-twice]')?.textContent).toContain('who');

    await typeInto('[data-map-row]:nth-child(2) [data-map-value]', 'loud');
    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[0]?.[0].graph?.steps[3]?.action).toEqual({
      type: 'run_pipeline',
      named_args: { who: '{user}' },
    });

    await typeInto('[data-map-row]:nth-child(2) [data-map-name]', 'mood');
    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[1]?.[0].graph?.steps[3]?.action).toEqual({
      type: 'run_pipeline',
      named_args: { who: '{user}', mood: 'loud' },
    });
  });

  it('reads aloud the text of the earlier Send message step without typing it again', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-action="speak"]');

    const trigger = document.body.querySelector<HTMLButtonElement>(
      '[data-step-field="text"] [data-earlier-text]',
    )!;

    trigger.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await flushPromises();

    const option = document.body.querySelector<HTMLElement>('[data-earlier-option]')!;

    expect(option.textContent).toContain('Step 1.1, Send message');
    expect(option.textContent).toContain('hi there');

    option.click();
    await flushPromises();
    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[0]?.[0].graph?.steps[3]?.action).toEqual({
      type: 'speak',
      text: 'hi there',
    });
  });

  it('picks a voice the bot lists, and says why one it cannot use is off', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-action="speak"]');
    await press('[data-step-field="voice"] button');

    const jenny = document.body.querySelector<HTMLElement>('[data-picker-option="jenny"]')!;

    expect(jenny.hasAttribute('data-disabled')).toBe(true);
    expect(jenny.textContent).toContain('Needs the voice pack');

    await press('[data-picker-option="guy"]');

    expect(document.body.querySelector('[data-step-field="voice"] button')?.textContent).toContain(
      'Guy',
    );

    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[0]?.[0].graph?.steps[3]?.action).toEqual({
      type: 'speak',
      voice: 'guy',
    });
  });

  it('shows what the bot finds beyond its first page, and says so only when it finds nothing', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-action="speak"]');
    await press('[data-step-field="voice"] button');
    await find('Ava');

    const popover = (): string =>
      document.body.querySelector('[data-slot="popover-content"]')?.textContent ?? '';

    expect(document.body.querySelector('[data-picker-option="ava"]')).not.toBeNull();
    expect(popover()).not.toContain(en.dashboard.pipelines.workbench.picker.noMatch);

    await find('zzz');

    expect(popover()).toContain(en.dashboard.pipelines.workbench.picker.noMatch);
  });

  it('names a chosen item from beyond the first page, not its id', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-action="speak"]');
    await press('[data-step-field="voice"] button');
    await find('Ava');
    await press('[data-picker-option="ava"]');

    // The search clears on a choice, so the list falls back to the first page, where Ava is not.
    await new Promise((resolve) => setTimeout(resolve, 300));

    await flushPromises();

    expect(
      document.body.querySelector('[data-step-field="voice"] button')?.textContent?.trim(),
    ).toBe('Ava');
  });

  it('keeps typed words as the setting, so it can fill in from the run', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-action="speak"]');
    await press('[data-step-field="voice"] button');

    const search = document.body.querySelector<HTMLInputElement>(
      '[data-slot="popover-content"] input',
    )!;

    search.value = '{user.voice}';
    search.dispatchEvent(new Event('input'));
    await flushPromises();
    await press('[data-picker-typed]');
    await press('[data-workbench-save]');

    expect(save.mutateAsync.mock.calls[0]?.[0].graph?.steps[3]?.action).toEqual({
      type: 'speak',
      voice: '{user.voice}',
    });
  });

  it('says why a list the bot cannot reach is empty', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-action="speak"]');
    await press('[data-step-field="channel_id"] button');

    expect(document.body.querySelector('[data-picker-unavailable]')?.textContent?.trim()).toBe(
      'Discord is not connected.',
    );
  });

  it('hides every change for a role that cannot change pipelines', async () => {
    held.value = ['pipelines:read'];
    await open();
    await press('[data-step-id="hi"] button');

    expect(document.body.querySelector('[data-workbench-save]')).toBeNull();
    expect(document.body.querySelector('[data-step-remove]')).toBeNull();
    expect(document.body.querySelector('[data-workbench-add]')).toBeNull();
    expect(fieldInput('message').closest('fieldset')?.disabled).toBe(true);
  });
});

const mark = (id: string, part: string): string | undefined =>
  card(id).querySelector<HTMLElement>(`:scope > div > button [data-run-${part}]`)?.textContent?.trim();
const stateOf = (id: string): string | undefined =>
  card(id).querySelector<HTMLElement>(':scope > div > button [data-run-state]')?.dataset.state;

describe('the pipeline actions in the bar', () => {
  const powerSwitch = (): HTMLButtonElement =>
    document.body.querySelector<HTMLButtonElement>('[data-workbench-power] [role="switch"]')!;

  it('turns the pipeline off without sending the steps', async () => {
    await open();

    expect(document.body.querySelector('[data-workbench-power]')!.textContent).toContain('Enabled');
    expect(powerSwitch().getAttribute('aria-checked')).toBe('true');

    powerSwitch().click();
    await flushPromises();

    expect(save.mutate).toHaveBeenCalledTimes(1);
    expect(save.mutate.mock.calls[0]![0]).toEqual({ id: 'p1', isEnabled: false });
  });

  it('deletes only after the confirm that names what starts it, then leaves despite unsaved edits', async () => {
    await open();
    await press('[data-step-id="pause"] button');
    await press('[data-step-remove]');
    await press('[data-editor-delete]');

    const dialog = document.body.querySelector<HTMLElement>('[role="alertdialog"]')!;

    expect(dialog.textContent).toContain('Delete Roast?');
    expect(dialog.textContent).toContain('When someone types !roast, nothing runs anymore.');
    expect(removing.mutateAsync).not.toHaveBeenCalled();

    await press('[data-confirm-action]');

    expect(removing.mutateAsync).toHaveBeenCalledWith('p1');
    expect(router.currentRoute.value.fullPath).toBe('/app/pipelines');
  });

  it('shows only the state to a role that cannot change pipelines', async () => {
    held.value = ['pipelines:read'];
    await open();

    expect(document.body.querySelector('[data-workbench-power]')).toBeNull();

    expect(document.body.querySelector('[data-workbench-power-state]')?.textContent?.trim()).toBe(
      'On',
    );

    expect(document.body.querySelector('[data-editor-delete]')).toBeNull();
  });
});

describe('the Runs view', () => {
  async function openRuns(): Promise<void> {
    await open();

    await press('[data-workbench-runs]');
  }

  const runRows = (): HTMLElement[] => [
    ...document.body.querySelectorAll<HTMLElement>('[data-run]'),
  ];

  it('opens beside the steps and lists the stored runs of this pipeline, with outcome, age, length and error', async () => {
    stored.asked.length = 0;
    await openRuns();

    expect(router.currentRoute.value.query.view).toBe('runs');
    expect(document.body.querySelector('[data-workbench-canvas]')).not.toBeNull();
    expect(stored.asked).toContain('p1');

    const rows = runRows().map((row) => row.textContent?.replace(/\s+/g, ' ').trim());

    expect(rows[0]).toContain('Failed');
    expect(rows[0]).toContain('took 1.3 sec');
    expect(rows[0]).toContain('Twitch refused the message');
    expect(rows[1]).toContain('Done');
    expect(rows[1]).toContain('took 340 ms');
  });

  it('gives every stored outcome a word, never the raw status', async () => {
    const words = {
      completed: 'Done',
      stopped: 'Stopped',
      failed: 'Failed',
      partially_failed: 'Failed partway',
      timed_out: 'Took too long',
      // cspell:disable-next-line -- the server's status word
      cancelled: 'Canceled',
      suspended: 'Waiting',
      limit_reached: 'Stopped at a limit',
      unknown: 'Stopped at a limit',
    };
    const before = [...stored.runs];
    const runs = Object.keys(words).map((status, index) => ({
      ...before[0]!,
      id: 100 + index,
      status,
    }));

    stored.runs.splice(0, stored.runs.length, ...runs);

    try {
      await openRuns();

      const rows = runRows().map((row) => row.textContent ?? '');
      const unnamed = Object.values(words).filter((word, index) => !rows[index]?.includes(word));

      expect(unnamed).toEqual([]);
    } finally {
      stored.runs.splice(0, stored.runs.length, ...before);
    }
  });

  it('marks a test run, and only a test run', async () => {
    await openRuns();

    const marked = runRows().map(
      (row) => row.querySelector('[data-run-test]')?.textContent?.trim() ?? null,
    );

    expect(marked).toEqual([null, 'Test run']);
  });

  it('opens a run to say what each step did, in the order they ran', async () => {
    await openRuns();

    runRows()[0]!.querySelector<HTMLElement>('button')!.click();
    await flushPromises();

    const steps = [...document.body.querySelectorAll<HTMLElement>('[data-run-step]')].map(
      (step) => step.textContent?.replace(/\s+/g, ' ').trim(),
    );

    expect(steps).toHaveLength(2);
    expect(steps[0]).toMatch(/^Step 1: Wait\s*300 ms\s*Done$/);

    expect(steps[1]).toMatch(
      /^Step 2: Send message\s*900 ms\s*Failed\s*Twitch refused the message$/,
    );
  });
});

describe('a test run', () => {
  it('runs the draft on the canvas and marks what each step did', async () => {
    await open();
    await press('[data-workbench-test]');

    const ask = testing.mutateAsync.mock.calls[0]?.[0];

    expect(ask?.id).toBe('p1');
    expect(ask?.variables).toEqual({});

    expect(ask?.graph?.steps.map((item: PipelineStep) => item.id)).toEqual(['check', 'hi', 'pause']);

    expect([stateOf('check'), stateOf('hi'), stateOf('pause')]).toEqual([
      'done',
      'done',
      'skipped',
    ]);

    expect(mark('check', 'taken')).toBe('This run: Yes');
    expect(mark('hi', 'output')).toBe('Would say: hi there');
    expect(card('pause').querySelector(':scope > div > button')?.className).toContain('border-dashed');

    expect(document.body.querySelector('[data-run-summary]')?.textContent?.trim()).toContain(
      'Test run 1: 2 steps ran.',
    );
  });

  it('says a failed step failed, with the reason', async () => {
    testing.mutateAsync.mockResolvedValue({
      ...ran,
      success: false,
      trace: [
        {
          stepId: 'pause',
          stepType: 'wait',
          variableChanges: [],
          error: 'No seconds set.',
        },
      ],
    } as unknown as PipelineTestRun);

    await open();
    await press('[data-workbench-test]');

    expect(stateOf('pause')).toBe('failed');
    expect(mark('pause', 'error')).toBe('No seconds set.');
  });

  it('clears the marks once the draft changes, or on Clear test run', async () => {
    await open();
    await press('[data-workbench-test]');
    await press('[data-workbench-test]');

    expect(stateOf('hi')).toBeUndefined();
    expect(document.body.querySelector('[data-run-summary]')).toBeNull();

    await press('[data-workbench-test]');
    await press('[data-step-id="pause"] button');
    await press('[data-step-remove]');

    expect(stateOf('hi')).toBeUndefined();
  });

  it('counts each run again in the summary', async () => {
    await open();
    await press('[data-workbench-test]');
    await press('[data-run-again]');

    expect(testing.mutateAsync).toHaveBeenCalledTimes(2);

    expect(document.body.querySelector('[data-run-summary]')?.textContent?.trim()).toContain(
      'Test run 2: 2 steps ran.',
    );
  });
});

describe('testing one step alone', () => {
  it('runs only the picked step and shows what it did, without the others', async () => {
    testing.mutateAsync.mockResolvedValue({
      ...ran,
      chatOutput: ['hi there'],
      trace: [
        {
          stepType: 'send_message',
          variableChanges: [],
          output: 'Would say: hi there',
        },
      ],
    } as unknown as PipelineTestRun);

    await open();
    await press('[data-step-id="hi"] button');
    await press('[data-step-test]');

    const ask = testing.mutateAsync.mock.calls[0]?.[0];

    expect(ask?.step).toEqual({ type: 'send_message', message: 'hi there' });
    expect(ask?.graph).toBeUndefined();
    expect(document.body.querySelector('[data-step-test-result]')?.textContent).toContain('Would say: hi there');
    expect(document.body.querySelector('[data-run-summary]')).toBeNull();
  });

  it('says why a single step failed', async () => {
    testing.mutateAsync.mockResolvedValue({
      ...ran,
      success: false,
      trace: [
        {
          stepType: 'wait',
          variableChanges: [],
          error: 'No seconds set.',
        },
      ],
    } as unknown as PipelineTestRun);

    await open();
    await press('[data-step-id="pause"] button');
    await press('[data-step-test]');

    expect(document.body.querySelector('[data-step-test-result]')?.textContent).toContain('No seconds set.');
  });

  it('offers no step test to a person who cannot change pipelines', async () => {
    held.value = ['pipelines:read'];
    await open();
    await press('[data-step-id="hi"] button');

    expect(document.body.querySelector('[data-step-test]')).toBeNull();
  });
});

describe('a live test run', () => {
  const liveRan = {
    ...ran,
    mode: 'live',
    realSteps: ['send_message'],
    warnings: ['No browser source is open to show the alert.'],
  } as unknown as PipelineTestRun;

  async function chooseMode(label: string): Promise<void> {
    const item = [...document.body.querySelectorAll<HTMLElement>('[data-run-mode] [data-segment]')].find(
      (segment) => segment.textContent?.trim() === label,
    );

    item!.click();
    await flushPromises();
  }

  const dialog = (): HTMLElement | null => document.body.querySelector<HTMLElement>('[data-live-dialog]');

  it('sends a dry run by default, with no live mode', async () => {
    await open();
    await press('[data-workbench-test]');

    expect(testing.mutateAsync).toHaveBeenCalledTimes(1);
    expect(testing.mutateAsync.mock.calls[0]![0].mode ?? 'dry').toBe('dry');
    expect(dialog()).toBeNull();
  });

  it('opens the confirm on Run live and sends nothing until Run now', async () => {
    await open();
    await chooseMode('Run live');
    await press('[data-workbench-test]');

    expect(dialog()).not.toBeNull();
    expect(testing.mutateAsync).not.toHaveBeenCalled();

    await press('[data-live-confirm]');

    expect(testing.mutateAsync).toHaveBeenCalledTimes(1);
    expect(testing.mutateAsync.mock.calls[0]![0].mode).toBe('live');

    expect(testing.mutateAsync.mock.calls[0]![0].graph?.steps.map((item) => item.id)).toEqual([
      'check',
      'hi',
      'pause',
    ]);

    expect(dialog()).toBeNull();
  });

  it('sends nothing when the confirm is canceled', async () => {
    await open();
    await chooseMode('Run live');
    await press('[data-workbench-test]');
    await press('[data-live-cancel]');

    expect(testing.mutateAsync).not.toHaveBeenCalled();
    expect(dialog()).toBeNull();
    expect(document.body.querySelector('[data-run-summary]')).toBeNull();
  });

  it('lists the draft steps of this pipeline in the confirm', async () => {
    await open();
    await chooseMode('Run live');
    await press('[data-workbench-test]');

    const chat = dialog()!.querySelector('[data-live-group="chat"]');

    expect(chat?.textContent).toContain('Send message');
    expect(dialog()!.querySelector('[data-live-group="other"]')?.textContent).toContain('Wait');
  });

  it('shows what ran for real, every warning, and the step trace after the run', async () => {
    testing.mutateAsync.mockResolvedValue(liveRan);

    await open();
    await chooseMode('Run live');
    await press('[data-workbench-test]');
    await press('[data-live-confirm]');

    const result = document.body.querySelector<HTMLElement>('[data-live-result]')!;

    expect(result.querySelector('[data-live-real-steps]')?.textContent).toContain('Send message');

    const warnings = [...result.querySelectorAll('[data-live-warning]')].map(
      (line) => line.textContent?.trim(),
    );

    expect(warnings).toEqual(['No browser source is open to show the alert.']);
    expect(mark('hi', 'output')).toBe('Would say: hi there');
    expect(stateOf('check')).toBe('done');
  });

  it('shows no live result after a dry run', async () => {
    await open();
    await press('[data-workbench-test]');

    expect(document.body.querySelector('[data-live-result]')).toBeNull();
  });

  it('says plainly that a live run of this pipeline is already running on a 409', async () => {
    testing.mutateAsync.mockRejectedValue(new ApiError('pipeline test run', 409));

    await open();
    await chooseMode('Run live');
    await press('[data-workbench-test]');
    await press('[data-live-confirm]');

    expect(document.body.querySelector('[data-live-error]')?.textContent?.trim()).toBe(
      'A live run of this pipeline is already running. Wait for it to finish.',
    );

    expect(document.body.querySelector('[data-live-result]')).toBeNull();
  });

  it('says plainly that the person may not run it live on a 403', async () => {
    testing.mutateAsync.mockRejectedValue(new ApiError('pipeline test run', 403));

    await open();
    await chooseMode('Run live');
    await press('[data-workbench-test]');
    await press('[data-live-confirm]');

    expect(document.body.querySelector('[data-live-error]')?.textContent?.trim()).toBe(
      'You may not run this pipeline live.',
    );
  });

  it('clears the error line on the next try', async () => {
    testing.mutateAsync.mockRejectedValueOnce(new ApiError('pipeline test run', 409));
    testing.mutateAsync.mockResolvedValue(liveRan);

    await open();
    await chooseMode('Run live');
    await press('[data-workbench-test]');
    await press('[data-live-confirm]');

    expect(document.body.querySelector('[data-live-error]')).not.toBeNull();

    await press('[data-workbench-test]');
    await press('[data-live-confirm]');

    expect(document.body.querySelector('[data-live-error]')).toBeNull();
    expect(document.body.querySelector('[data-live-result]')).not.toBeNull();
  });

  it('asks again before Run again repeats a live run', async () => {
    testing.mutateAsync.mockResolvedValue(liveRan);

    await open();
    await chooseMode('Run live');
    await press('[data-workbench-test]');
    await press('[data-live-confirm]');
    await press('[data-run-again]');

    expect(dialog()).not.toBeNull();
    expect(testing.mutateAsync).toHaveBeenCalledTimes(1);
  });

  it('does not offer Run live to a person who can only view the pipeline', async () => {
    held.value = ['pipelines:read'];
    await open();

    expect(document.body.querySelector('[data-run-mode]')).toBeNull();
    expect(document.body.textContent).not.toContain('Run live');
  });
});

describe('the Runs view, live runs', () => {
  it('labels a live run as a manual live run', async () => {
    stored.runs.push({
      id: 8,
      pipelineId: 'p1',
      triggerKind: 'manual_live',
      status: 'completed',
      hostCallCount: 1,
      durationMs: 100,
      errorMessage: null,
      startedAt: '2026-10-12T10:00:00Z',
      completedAt: '2026-10-12T10:00:00Z',
    });

    try {
      await open();
      await press('[data-workbench-runs]');

      const labels = [...document.body.querySelectorAll<HTMLElement>('[data-run]')].map(
        (row) => row.querySelector('[data-run-live]')?.textContent?.trim() ?? null,
      );

      expect(labels).toEqual([null, null, 'Live run']);
    } finally {
      stored.runs.pop();
    }
  });
});

// Sortable lifts the card first: the lane notes where it sat, to put it back for Vue at the drop.
function lift(lane: HTMLElement, item: HTMLElement): void {
  Sortable.get(lane)!.option('onStart')!({ item } as unknown as Sortable.SortableEvent);
}

const handleOf = (id: string): HTMLButtonElement =>
  card(id).querySelector<HTMLButtonElement>('[data-step-handle]')!;

async function altKey(id: string, key: string): Promise<void> {
  handleOf(id).dispatchEvent(new KeyboardEvent('keydown', {
    key,
    altKey: true,
    bubbles: true,
    cancelable: true,
  }));

  await flushPromises();
}

// What Save sends for the moved steps: where each one sits and in which order.
async function savedShape(): Promise<string[]> {
  await press('[data-workbench-save]');

  const sent = save.mutateAsync.mock.calls.at(-1)?.[0].graph?.steps ?? [];

  return sent
    .map((item) =>
      `${item.id}@${item.parent_step_id ?? '-'}/${item.branch ?? '-'}:${item.order}`)
    .sort();
}

describe('moving a step', () => {
  it('gives each handle a name that says which step it moves', async () => {
    await open();

    expect(handleOf('pause').getAttribute('aria-label')).toBe('Move step 2');
    expect(handleOf('hi').getAttribute('aria-label')).toBe('Move step 1.1');
  });

  it('shows no handle to someone who may not change the pipeline', async () => {
    held.value = ['pipelines:read'];
    await open();

    expect(document.body.querySelector('[data-step-handle]')).toBeNull();
  });

  it('moves a step up with Alt and the arrow, says so, saves it and undoes it as one step', async () => {
    await open();
    await altKey('pause', 'ArrowUp');

    expect(card('pause').dataset.stepNumber).toBe('1');

    expect(document.body.querySelector('[data-move-announcer]')?.textContent).toBe(
      'Moved step 1 of 2',
    );

    expect(document.activeElement).toBe(handleOf('pause'));

    expect(await savedShape()).toEqual(['check@-/-:1', 'hi@check/then:0', 'pause@-/-:0']);

    await press('[data-workbench-undo]');

    expect(card('pause').dataset.stepNumber).toBe('2');

    expect(document.body.querySelector<HTMLButtonElement>('[data-workbench-undo]')?.disabled).toBe(
      true,
    );
  });

  it('puts a step into the block above it and takes it out again to just after the block', async () => {
    await open();
    await altKey('pause', 'ArrowRight');

    expect(card('check').contains(card('pause'))).toBe(true);
    expect(await savedShape()).toEqual(['check@-/-:0', 'hi@check/then:0', 'pause@check/then:1']);

    await altKey('pause', 'ArrowLeft');

    expect(card('check').contains(card('pause'))).toBe(false);
    expect(card('pause').dataset.stepNumber).toBe('2');

    // Back where it began, so the draft is the saved pipeline again and there is nothing to save.
    expect(saveButton().disabled).toBe(true);
  });

  it('does nothing at the end of the lane', async () => {
    await open();
    await altKey('pause', 'ArrowDown');

    expect(document.body.querySelector<HTMLButtonElement>('[data-workbench-undo]')?.disabled).toBe(
      true,
    );
  });

  it('takes a drop from the drag library into another lane, and puts the card back for Vue', async () => {
    await open();

    const top = card('pause').parentElement!;
    const yes = card('hi').parentElement!;
    const no = card('check').querySelector<HTMLElement>('[data-lane-kind="no"] ol')!;

    lift(top, card('pause'));
    yes.append(card('pause'));

    Sortable.get(top)!.option('onEnd')!({
      item: card('pause'),
      from: top,
      to: no,
      newDraggableIndex: 0,
    } as unknown as Sortable.SortableEvent);

    await flushPromises();

    expect(card('check').querySelector('[data-lane-kind="no"]')?.contains(card('pause'))).toBe(true);
    expect(await savedShape()).toEqual(['check@-/-:0', 'hi@check/then:0', 'pause@check/else:0']);
  });
});

type Live = { updatedAt?: string; graph: { steps: PipelineStep[] } };

// Three plain steps with different actions and values, so a card or the open details that shows another step's
// data after a move is seen at once.
const trio: PipelineStep[] = [
  step({
    id: 'alpha',
    order: 0,
    action: { type: 'send_message', message: 'alpha-text' },
  }),
  step({
    id: 'bravo',
    order: 1,
    action: { type: 'speak', text: 'bravo-text' },
  }),
  step({
    id: 'charlie',
    order: 2,
    action: { type: 'wait', seconds: 7 },
  }),
];

describe('a moved step shows its own data', () => {
  const live = reactive(pipeline) as unknown as Live;

  const order = (): (string | undefined)[] =>
    cards().map((item) => item.dataset.stepId);
  const titles = (): (string | undefined)[] =>
    order().map((stepId) => titleOf(stepId!));
  const details = (): (string | undefined)[] =>
    cards().map((item) =>
      item.querySelector('[data-step-detail]')?.textContent?.replace(/^[^:]*:\s*/, '').trim());
  const inspector = (): HTMLElement | null =>
    document.body.querySelector<HTMLElement>('[data-step-inspector]');

  beforeEach(() => {
    live.graph = { steps: trio };
  });

  afterEach(() => {
    live.graph = { steps };
  });

  async function openStep(id: string): Promise<void> {
    await press(`[data-step-id="${id}"] > div > button`);
  }

  it('starts with each card on its own step', async () => {
    await open();

    expect(order()).toEqual(['alpha', 'bravo', 'charlie']);
    expect(titles()).toEqual(['Send message', 'Speak', 'Wait']);
  });

  it('keeps the open details on the step a keyboard nudge moved, with its values and place', async () => {
    await open();
    await openStep('charlie');

    expect(fieldInput('seconds').value).toBe('7');

    await altKey('charlie', 'ArrowUp');

    expect(order()).toEqual(['alpha', 'charlie', 'bravo']);
    expect(titles()).toEqual(['Send message', 'Wait', 'Speak']);
    expect(numbers()).toEqual(['1', '2', '3']);
    expect(inspector()?.textContent).toContain('Wait');
    expect(inspector()?.textContent).toContain('Step 2');
    expect(fieldInput('seconds').value).toBe('7');

    await press('[data-workbench-undo]');

    expect(order()).toEqual(['alpha', 'bravo', 'charlie']);
    expect(titles()).toEqual(['Send message', 'Speak', 'Wait']);
    expect(inspector()?.textContent).toContain('Step 3');
    expect(fieldInput('seconds').value).toBe('7');
  });

  it('keeps the open details on the step a drop moved, and again after Undo', async () => {
    await open();
    await openStep('alpha');

    expect(fieldInput('message').value).toBe('alpha-text');

    const top = card('alpha').parentElement!;

    lift(top, card('alpha'));

    Sortable.get(top)!.option('onEnd')!({
      item: card('alpha'),
      from: top,
      to: top,
      newDraggableIndex: 2,
    } as unknown as Sortable.SortableEvent);

    await flushPromises();

    expect(order()).toEqual(['bravo', 'charlie', 'alpha']);
    expect(titles()).toEqual(['Speak', 'Wait', 'Send message']);
    expect(inspector()?.textContent).toContain('Step 3');
    expect(fieldInput('message').value).toBe('alpha-text');

    await press('[data-workbench-undo]');

    expect(order()).toEqual(['alpha', 'bravo', 'charlie']);
    expect(inspector()?.textContent).toContain('Step 1');
    expect(fieldInput('message').value).toBe('alpha-text');
  });

  it('shows each card with the settings of its own step, in the new order after every kind of move', async () => {
    await open();

    expect(details()).toEqual(['alpha-text', 'bravo-text', '7']);

    await altKey('charlie', 'ArrowUp');

    expect(details()).toEqual(['alpha-text', '7', 'bravo-text']);

    const top = card('alpha').parentElement!;

    lift(top, card('alpha'));

    Sortable.get(top)!.option('onEnd')!({
      item: card('alpha'),
      from: top,
      to: top,
      newDraggableIndex: 2,
    } as unknown as Sortable.SortableEvent);

    await flushPromises();

    expect(details()).toEqual(['7', 'bravo-text', 'alpha-text']);

    await press('[data-workbench-undo]');

    expect(details()).toEqual(['alpha-text', '7', 'bravo-text']);

    await press('[data-workbench-undo]');

    expect(details()).toEqual(['alpha-text', 'bravo-text', '7']);
  });

  it('tells two steps of the same action apart after one moves past the other', async () => {
    live.graph = {
      steps: [
        step({
          id: 'one',
          order: 0,
          action: { type: 'send_message', message: 'first-text' },
        }),
        step({
          id: 'two',
          order: 1,
          action: { type: 'send_message', message: 'second-text' },
        }),
      ],
    };

    await open();

    expect(details()).toEqual(['first-text', 'second-text']);

    await altKey('two', 'ArrowUp');

    expect(order()).toEqual(['two', 'one']);
    expect(details()).toEqual(['second-text', 'first-text']);
  });

  it('keeps the open details on its own step when another step moves around it', async () => {
    await open();
    await openStep('bravo');
    await altKey('charlie', 'ArrowUp');
    await altKey('charlie', 'ArrowUp');

    expect(order()).toEqual(['charlie', 'alpha', 'bravo']);
    expect(titles()).toEqual(['Wait', 'Send message', 'Speak']);
    expect(inspector()?.textContent).toContain('Speak');
    expect(inspector()?.textContent).toContain('Step 3');
    expect(fieldInput('text').value).toBe('bravo-text');
  });

  it('moves the field value with the step when the open step swaps with its neighbor', async () => {
    await open();
    await openStep('alpha');
    await altKey('alpha', 'ArrowDown');

    expect(order()).toEqual(['bravo', 'alpha', 'charlie']);
    expect(fieldInput('message').value).toBe('alpha-text');

    await openStep('bravo');

    expect(fieldInput('text').value).toBe('bravo-text');
  });
});

describe('the unsaved draft in this browser', () => {
  const draftKey = 'nomnomz.draft.c1.p1';
  const live = reactive(pipeline) as unknown as Live;
  const later = (): Promise<void> =>
    new Promise((done) => setTimeout(done, 450));
  const stored = () =>
    JSON.parse(localStorage.getItem(draftKey) ?? 'null');
  const banner = (): HTMLElement | null =>
    document.body.querySelector<HTMLElement>('[data-draft-banner]');

  async function removePause(): Promise<void> {
    await press('[data-step-id="pause"] button');
    await press('[data-step-remove]');
  }

  async function editThenReopen(): Promise<void> {
    await open();
    await removePause();
    await later();
    mounted?.unmount();
    mounted = null;
    await open();
  }

  beforeEach(() => {
    localStorage.clear();
    live.updatedAt = 'v1';
  });

  afterEach(() => {
    delete live.updatedAt;
    live.graph = { steps };
    localStorage.clear();
    vi.restoreAllMocks();
  });

  it('writes the edited steps with the saved version, and drops them when the edit is undone', async () => {
    await open();
    await removePause();
    await later();

    expect(stored().version).toBe('v1');
    expect(stored().value.map((item: PipelineStep) => item.id)).toEqual(['check', 'hi']);

    await press('[data-workbench-undo]');
    await later();

    expect(localStorage.getItem(draftKey)).toBeNull();
  });

  it('offers the stored draft on the next open, and Restore is one undo step', async () => {
    await editThenReopen();

    expect(banner()?.textContent).toContain('You have unsaved changes from');
    expect(numbers()).toEqual(['1', '1.1', '2']);

    await press('[data-draft-restore]');

    expect(numbers()).toEqual(['1', '1.1']);
    expect(banner()).toBeNull();

    await press('[data-workbench-undo]');

    expect(numbers()).toEqual(['1', '1.1', '2']);
    expect(document.body.querySelector<HTMLButtonElement>('[data-workbench-undo]')?.disabled).toBe(true);
  });

  it('removes the entry on Discard and keeps the saved steps', async () => {
    await editThenReopen();
    await press('[data-draft-discard]');

    expect(banner()).toBeNull();
    expect(numbers()).toEqual(['1', '1.1', '2']);
    expect(localStorage.getItem(draftKey)).toBeNull();
  });

  it('says the saved pipeline changed when the draft started from an older version', async () => {
    await editThenReopen();
    mounted?.unmount();
    mounted = null;
    live.updatedAt = 'v2';
    await open();

    expect(banner()?.textContent).toContain('The saved pipeline changed since');
    expect(numbers()).toEqual(['1', '1.1', '2']);
  });

  it('shows no offer for a draft of another pipeline', async () => {
    localStorage.setItem(
      'nomnomz.draft.c1.p2',
      JSON.stringify({
        version: 'v1',
        savedAt: 5,
        value: [],
      }),
    );

    await open();

    expect(banner()).toBeNull();
  });

  it('removes the entry when the draft is saved', async () => {
    await open();
    await removePause();
    await later();
    expect(stored()).not.toBeNull();

    await press('[data-workbench-save]');

    // The bot answers the save: the saved pipeline now holds the edit.
    live.graph = { steps: save.mutateAsync.mock.calls[0]?.[0].graph?.steps ?? [] };
    live.updatedAt = 'v2';
    await flushPromises();
    await later();

    expect(localStorage.getItem(draftKey)).toBeNull();
  });

  it('keeps working when storage throws on read and on write', async () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked');
    });

    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('quota');
    });

    await open();
    await removePause();
    await later();

    expect(banner()).toBeNull();
    expect(numbers()).toEqual(['1', '1.1']);
  });

  it('warns before the tab closes while changes are unsaved, and not when clean', async () => {
    await open();

    const clean = new Event('beforeunload', { cancelable: true });

    window.dispatchEvent(clean);
    expect(clean.defaultPrevented).toBe(false);

    await removePause();

    const dirty = new Event('beforeunload', { cancelable: true });

    window.dispatchEvent(dirty);
    expect(dirty.defaultPrevented).toBe(true);
  });
});

describe('an "only if" step', () => {
  // 1 say hi to mods, only if a mod; 2 wait with no seconds set.
  const onlyIf = [
    step({
      id: 'greet',
      condition: { type: 'user_role', min_role: 'moderator' },
      action: { type: 'send_message', message: 'hi mods' },
    }),
    step({
      id: 'pause',
      order: 1,
      action: { type: 'wait' },
    }),
  ];
  const kept = pipeline.graph;

  beforeEach(() => {
    pipeline.graph = { steps: onlyIf };
  });

  afterEach(() => {
    pipeline.graph = kept;
  });

  const lanesOf = (id: string): HTMLElement[] =>
    [...card(id).querySelectorAll<HTMLElement>('[data-step-lane]')];
  const meaningOf = (id: string, lane: number): string | undefined =>
    lanesOf(id)[lane]?.querySelector('[data-lane-meaning]')?.textContent?.trim();

  it('opens with a Yes lane that runs the step and a No lane that skips it', async () => {
    await open();

    expect(lanesOf('greet').map((lane) =>
      lane.dataset.laneKind)).toEqual(['yes', 'no']);

    expect(meaningOf('greet', 0)).toBe('Runs this step.');
    expect(meaningOf('greet', 1)).toBe('Skips this step. The run goes on.');
    expect(saveButton().disabled).toBe(true);
  });

  it('saves the same "only if" it opened with, beside an other change', async () => {
    await open();
    await press('[data-step-id="pause"] button');
    await type('seconds', '5');
    await press('[data-workbench-save]');

    const sent = save.mutateAsync.mock.calls[0]?.[0].graph?.steps;

    expect(sent?.[0]).toEqual(onlyIf[0]);

    expect(sent?.map((each) =>
      each.block_kind)).toEqual([null, null]);
  });

  it('turns into a real check when a step goes under No, and one Undo takes it back', async () => {
    await open();
    await press('[data-step-id="greet"] [data-lane-kind="no"] [data-lane-add]');
    await press('[data-palette-action="wait"]');

    const check = cards().find((each) =>
      each.dataset.stepNumber === '1');

    expect(numbers()).toEqual(['1', '1.1', '1.1', '2']);
    expect(check?.querySelector('[data-step-title]')?.textContent?.trim()).toBe('If, otherwise');
    expect(card('greet').dataset.stepNumber).toBe('1.1');
    expect(card('greet').querySelector('[data-step-condition]')).toBeNull();

    await press('[data-workbench-undo]');

    expect(numbers()).toEqual(['1', '2']);

    expect(lanesOf('greet').map((lane) =>
      lane.dataset.laneKind)).toEqual(['yes', 'no']);

    expect(saveButton().disabled).toBe(true);
  });

  it('folds the lanes of a check and opens them again', async () => {
    await open();
    await press('[data-step-id="greet"] [data-check-fold]');

    expect(lanesOf('greet')).toEqual([]);

    await press('[data-step-id="greet"] [data-check-fold]');

    expect(lanesOf('greet')).toHaveLength(2);
  });

  it('folds every check at once', async () => {
    await open();
    await press('[data-workbench-fold-all]');

    expect(document.body.querySelectorAll('[data-step-lane]')).toHaveLength(0);
  });

  it('says on the card where the run stops', async () => {
    pipeline.graph = { steps: [{ ...onlyIf[0]!, stop_on_match: true }, onlyIf[1]!] };
    await open();

    expect(card('greet').querySelector('[data-step-stops]')?.textContent?.trim()).toBe(
      'The run stops here when the check passes.',
    );

    expect(card('pause').querySelector('[data-step-stops]')).toBeNull();
  });
});

// Each card as "number title", top to bottom, so a test reads where a new step landed.
const placed = (): string[] =>
  cards().map((item) =>
    `${item.dataset.stepNumber} ${item.querySelector('[data-step-title]')?.textContent?.trim()}`);

describe('adding a step exactly where the person wants it', () => {
  const saved = window.matchMedia;

  beforeEach(() => {
    pipeline.graph = { steps };
  });

  afterEach(() => {
    window.matchMedia = saved;
  });

  it('adds a step first, between two steps and in an empty lane, in that order', async () => {
    await open();
    await press('[data-insert-before="check"] button');

    expect(document.body.querySelector('[data-palette-target]')?.textContent?.trim()).toBe(
      'Adds before step 1',
    );

    await press('[data-palette-action="wait"]');

    expect(placed()).toEqual(['1 Wait', '2 If, otherwise', '2.1 Send message', '3 Wait']);

    await press('[data-insert-before="pause"] button');
    await press('[data-palette-action="send_message"]');

    expect(placed()).toEqual([
      '1 Wait',
      '2 If, otherwise',
      '2.1 Send message',
      '3 Send message',
      '4 Wait',
    ]);

    await press('[data-step-id="check"] [data-lane-kind="no"] [data-lane-add]');
    await press('[data-palette-action="wait"]');

    const lanes = [...card('check').querySelectorAll<HTMLElement>('[data-step-lane]')];

    expect(lanes[1]?.querySelector('[data-step-title]')?.textContent?.trim()).toBe('Wait');

    expect(placed()).toEqual([
      '1 Wait',
      '2 If, otherwise',
      '2.1 Send message',
      '2.1 Wait',
      '3 Send message',
      '4 Wait',
    ]);
  });

  it('focuses the first empty field of the new step', async () => {
    await open();
    await press('[data-workbench-add]');
    await press('[data-palette-action="send_message"]');

    expect(document.activeElement).toBe(fieldInput('message'));
  });

  it('opens the step search with the slash key while the palette waits in its drawer', async () => {
    setWidth(1400);
    await open();

    expect(document.body.querySelector('[data-step-palette]')).toBeNull();

    document.dispatchEvent(new KeyboardEvent('keydown', { key: '/', bubbles: true }));
    await flushPromises();

    expect(document.activeElement).toBe(document.body.querySelector('[data-step-palette] input'));
  });
});

// A saved pipeline with a switch case, two random paths and a block that stored both dead switches.
describe('switch cases, random paths and block switches', () => {
  const branching: PipelineStep[] = [
    step({
      id: 'sw',
      block_kind: 'switch',
      block_config: { value: '{args.1}' },
      action: { type: 'block' },
      continue_on_error: true,
      stop_on_match: true,
      condition: {
        type: 'comparison',
        operator: 'gt',
        left: '{args.count}',
        right: '2',
        negate: false,
      },
    }),
    step({
      id: 'red',
      parent_step_id: 'sw',
      block_kind: 'switch_case',
      block_config: { match: 'red' },
      action: { type: 'block' },
    }),
    step({
      id: 'dice',
      order: 1,
      block_kind: 'random_branch',
      action: { type: 'block' },
    }),
    step({
      id: 'heads',
      parent_step_id: 'dice',
      block_kind: 'random_case',
      block_config: { weight: 3 },
      action: { type: 'block' },
    }),
    step({
      id: 'tails',
      parent_step_id: 'dice',
      order: 1,
      block_kind: 'random_case',
      block_config: { weight: 1 },
      action: { type: 'block' },
    }),
    step({
      id: 'pause',
      order: 2,
      action: { type: 'wait' },
    }),
  ];
  const kept = pipeline.graph;

  beforeEach(() => {
    pipeline.graph = { steps: branching };
  });

  afterEach(() => {
    pipeline.graph = kept;
  });

  const openLane = async (id: string, lane: number): Promise<void> => {
    card(id).querySelectorAll<HTMLButtonElement>('[data-lane-open]')[lane]!.click();
    await settle();
  };

  const sentStep = (id: string): PipelineStep | undefined =>
    save.mutateAsync.mock.calls[0]?.[0].graph?.steps.find((each: PipelineStep) =>
      each.id === id);

  it('saves the stored case, paths and block switches as they were', async () => {
    await open();
    await press('[data-step-id="pause"] button');
    await type('seconds', '5');
    await press('[data-workbench-save]');

    const sent = save.mutateAsync.mock.calls[0]?.[0].graph?.steps;

    expect(sent?.slice(0, 5)).toEqual(branching.slice(0, 5));
  });

  it('opens a case from its lane title and saves what it matches', async () => {
    await open();
    await openLane('sw', 0);
    await type('match', 'blue');
    await press('[data-workbench-save]');

    expect(sentStep('red')?.block_config).toEqual({ match: 'blue' });
  });

  it('opens a random path from its lane title and saves its weight', async () => {
    await open();
    await openLane('dice', 1);

    expect(document.body.querySelector('[data-step-test]')).toBeNull();
    expect(document.body.querySelector('[data-step-duplicate]')).toBeNull();

    await type('weight', '5');
    await press('[data-workbench-save]');

    expect(sentStep('tails')?.block_config).toEqual({ weight: 5 });
  });

  it('shows neither step switch, nor what it would say, on a block', async () => {
    await open();

    expect(card('sw').querySelector('[data-step-stops]')).toBeNull();

    await press('[data-step-id="sw"] button');

    expect(document.body.querySelector('[data-step-field="continue_on_error"]')).toBeNull();
    expect(document.body.querySelector('[data-step-field="stop_on_match"]')).toBeNull();
  });
});

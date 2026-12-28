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
import { ref, type Component } from 'vue';

import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import { i18n } from '@/i18n';
import { toLocalInput } from '@/lib/time';

import CommercialPanel from '../CommercialPanel.vue';
import en from '../i18n/en.json';
import RaidRulesPanel from '../RaidRulesPanel.vue';
import SchedulePanel from '../SchedulePanel.vue';

type Params = { path?: Record<string, unknown>; query?: Record<string, unknown> };
type Options = { params?: Params; body?: unknown };
type Call = {
  method: string;
  path: string;
  body: unknown;
  pathParams: unknown;
  query: unknown;
};

const calls: Call[] = [];
const refusal = { body: null as object | null };
const heldVacation = { window: null as { startTime: string; endTime: string } | null };
const twitch = {
  isLive: true,
  broadcasterType: 'affiliate',
  isRecurring: true,
  provider: 'twitch',
};
let queries: QueryClient;

const segment = {
  id: 'seg1',
  startTime: '2026-10-20T18:00:00Z',
  endTime: '2026-10-20T20:00:00Z',
  title: 'Building the bot',
  category: { id: '1', name: 'Software and Game Development' },
  isRecurring: true,
  canceledUntil: null,
};

const rules = {
  preferredCategories: [{
    name: 'Just Chatting',
    weight: 5,
    label: 'Likes chatting',
  }],
  otherCategoryWeight: 0,
  otherCategoryLabel: 'Other',
  keywords: [],
  viewerBands: [],
  recency: {
    neverRaidedWeight: 3,
    steps: [],
    olderWeight: 1,
    olderNote: 'Long ago',
  },
  balance: {
    owedBaseWeight: 2,
    owedExtraWeight: 1,
    reciprocalWeight: 1,
  },
  followedWeight: 4,
};

const ok = (data: unknown): object => ({ data: { data }, response: { status: 200, ok: true } });

function answer(method: string, path: string, options?: Options) {
  calls.push({
    method,
    path,
    body: options?.body,
    pathParams: options?.params?.path,
    query: options?.params?.query,
  });

  if (method === 'GET' && path.endsWith('/live-ops/schedule'))
    return ok({
      segments: [{ ...segment, isRecurring: twitch.isRecurring }],
      vacation: heldVacation.window,
      broadcasterId: 'b',
    });

  if (method === 'GET' && path.endsWith('/channels/{channelId}/stream'))
    return ok({ isLive: twitch.isLive });

  if (method === 'GET' && path.endsWith('/rewards/availability'))
    return ok({
      channelPointsAvailable: twitch.broadcasterType !== '',
      broadcasterType: twitch.broadcasterType,
    });

  if (method === 'GET' && path === '/api/v{version}/channels')
    return ok([{
      id: 'c1',
      provider: twitch.provider,
      twitchChannelId: '141981764',
    }]);

  if (method === 'GET' && path.endsWith('/overlay-token'))
    return ok('key with space');

  if (method === 'GET' && path.endsWith('/scoring-rules'))
    return ok(rules);

  if (method === 'PATCH' && refusal.body !== null)
    return { error: refusal.body, response: { status: 400, ok: false } } as const satisfies object;

  if (method === 'PUT' && path.endsWith('/scoring-rules') && refusal.body !== null)
    return { error: refusal.body, response: { status: 400, ok: false } } as const satisfies object;

  if (method === 'PUT' && path.endsWith('/scoring-rules'))
    return ok(options?.body);

  if (method === 'GET' && path.endsWith('/stream/categories'))
    return ok([{
      id: '2',
      name: 'Software and Game Development',
      boxArtUrl: '',
    }]);

  return ok(null);
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options) => answer('GET', path, options),
    POST: async (path: string, options?: Options) => answer('POST', path, options),
    PUT: async (path: string, options?: Options) => answer('PUT', path, options),
    PATCH: async (path: string, options?: Options) => answer('PATCH', path, options),
    DELETE: async (path: string, options?: Options) => answer('DELETE', path, options),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channelId: ref('c1'),
    current: ref({
      login: 'stoney_eagle',
      displayName: 'Stoney_Eagle',
      isLive: false,
    }),
  }),
}));

const access = vi.hoisted(() => ({ held: [] as string[] }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => access.held.includes(key),
  }),
}));

const writeKeys = ['live-ops:schedule:write', 'live-ops:raids:write', 'live-ops:ads:write'];

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  access.held = writeKeys;
  calls.length = 0;
  refusal.body = null;
  heldVacation.window = null;
  twitch.isLive = true;
  twitch.broadcasterType = 'affiliate';
  twitch.isRecurring = true;
  twitch.provider = 'twitch';
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

async function show(panel: Component): Promise<void> {
  queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(panel, {
    attachTo: document.body,
    global: {
      plugins: [
        i18n,
        pinia,
        [VueQueryPlugin, { queryClient: queries }],
      ],
    },
  });

  await settle();
}

const pick = <T extends Element>(selector: string): T =>
  document.body.querySelector<T>(selector) as T;

async function press(selector: string): Promise<void> {
  pick<HTMLButtonElement>(selector).click();
  await settle();
}

async function typeInto(selector: string, value: string): Promise<void> {
  const box = pick<HTMLInputElement>(selector);

  box.value = value;
  box.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

const sent = (method: string): Call[] => calls.filter((call) => call.method === method);

async function submitDialog(): Promise<void> {
  pick<HTMLFormElement>('form').dispatchEvent(new Event('submit', { cancelable: true }));
  await settle();
}

describe('the segment dialog', () => {
  it('sends no segment of 1400 minutes: Twitch allows 1380 at most', async () => {
    await show(SchedulePanel);
    await press('[data-segment-add]');
    await typeInto('#segment-start', '2026-11-01T10:00');
    await typeInto('#segment-duration', '1400');

    expect(pick<HTMLInputElement>('#segment-duration').max).toBe('1380');

    await submitDialog();

    expect(sent('POST')).toHaveLength(0);
  });

  it('saves a new title of a weekly segment with no startTime', async () => {
    await show(SchedulePanel);
    await press('[data-segment-edit]');

    expect(pick<HTMLInputElement>('#segment-start').disabled).toBe(true);

    await typeInto('#segment-title', 'A new title');
    await submitDialog();

    expect(sent('PATCH')[0]?.body).toMatchObject({ title: 'A new title' });
    expect(sent('PATCH')[0]?.body).not.toHaveProperty('startTime');
  });

  it('stays open with the typed title and the reason when the save is refused', async () => {
    refusal.body = {
      status: 400,
      message: 'This time overlaps another segment.',
      code: 'VALIDATION_FAILED',
    };

    await show(SchedulePanel);
    await press('[data-segment-edit]');
    await typeInto('#segment-title', 'A new title');
    await submitDialog();

    expect(pick('[data-form-error]').textContent).toContain('This time overlaps another segment.');
    expect(pick<HTMLInputElement>('#segment-title').value).toBe('A new title');
  });

  it('sends the startTime of a one-time segment only when it moved', async () => {
    twitch.isRecurring = false;
    await show(SchedulePanel);
    await press('[data-segment-edit]');
    await submitDialog();

    expect(sent('PATCH')[0]?.body).not.toHaveProperty('startTime');

    await press('[data-segment-edit]');
    await typeInto('#segment-start', '2026-11-01T10:00');
    await submitDialog();

    expect(sent('PATCH')[1]?.body).toHaveProperty('startTime');
  });

  it('keeps a new segment weekly for a channel that is not Affiliate or Partner', async () => {
    twitch.broadcasterType = '';
    await show(SchedulePanel);
    await press('[data-segment-add]');

    const weekly = pick<HTMLButtonElement>('[data-labeled-switch] button[role="switch"]');

    expect(weekly.getAttribute('aria-checked')).toBe('true');
    expect(weekly.disabled).toBe(true);
    expect(document.body.textContent).toContain('Only Affiliates and Partners can plan a one-time stream.');
  });
});

describe('the calendar link', () => {
  it('copies the public Twitch calendar of this channel, with no token and no overlay key', async () => {
    access.held = [...writeKeys, 'widget:read'];
    await show(SchedulePanel);

    const url = String(mounted?.findComponent(CopyLinkButton).props('url'));

    expect(url).toBe('https://api.twitch.tv/helix/schedule/icalendar?broadcaster_id=141981764');
    expect(new URL(url).searchParams.has('token')).toBe(false);
    expect(url).not.toContain('key');
    expect(calls.some((call) => call.path.endsWith('/overlay-token'))).toBe(false);
  });

  it('shows no calendar button for a channel without a Twitch id', async () => {
    twitch.provider = 'kick';
    access.held = [...writeKeys, 'widget:read'];
    await show(SchedulePanel);

    expect(document.body.querySelector('[data-calendar-link]')).toBeNull();
  });
});

describe('the schedule panel', () => {
  it('cancels a segment with a PATCH that names the segment and sets isCanceled', async () => {
    await show(SchedulePanel);

    await press('[data-segment-cancel]');

    const patch = sent('PATCH')[0];

    expect(patch?.path).toBe('/api/v{version}/channels/{channelId}/live-ops/schedule/segment/{segmentId}');
    expect(patch?.pathParams).toMatchObject({ channelId: 'c1', segmentId: 'seg1' });
    expect(patch?.body).toEqual({ isCanceled: true });
  });

  it('deletes a segment only after the confirm, with a DELETE that names the segment, then reads again', async () => {
    await show(SchedulePanel);
    const readsBefore = calls.filter((call) => call.method === 'GET').length;

    await press('[data-row-delete]');

    expect(sent('DELETE')).toHaveLength(0);
    expect(document.body.textContent).toContain('Delete');

    await press('[data-confirm-action]');

    const removed = sent('DELETE')[0];

    expect(sent('DELETE')).toHaveLength(1);
    expect(removed?.path).toBe('/api/v{version}/channels/{channelId}/live-ops/schedule/segment/{segmentId}');
    expect(removed?.pathParams).toMatchObject({ channelId: 'c1', segmentId: 'seg1' });
    expect(calls.filter((call) => call.method === 'GET').length).toBeGreaterThan(readsBefore);
  });

  it('offers Save vacation only after the vacation changed, and sends the window, then reads again', async () => {
    await show(SchedulePanel);
    const readsBefore = calls.filter((call) => call.method === 'GET').length;

    expect(document.body.querySelector('[data-vacation-save]')).toBeNull();

    await press('[data-slot="setting-row"] button[role="switch"]');
    expect(pick<HTMLButtonElement>('[data-vacation-save]').disabled).toBe(true);

    await typeInto('#vacation-start', '2026-11-01T10:00');
    await typeInto('#vacation-end', '2026-11-08T10:00');
    expect(pick<HTMLButtonElement>('[data-vacation-save]').disabled).toBe(false);

    await press('[data-vacation-save]');

    expect(sent('PUT')[0]?.body).toMatchObject({ isVacationEnabled: true });
    expect(calls.filter((call) => call.method === 'GET').length).toBeGreaterThan(readsBefore);
  });

  it('keeps the vacation text someone typed when a new schedule arrives', async () => {
    await show(SchedulePanel);
    await press('[data-slot="setting-row"] button[role="switch"]');
    await typeInto('#vacation-start', '2026-11-01T10:00');

    heldVacation.window = { startTime: '2026-12-01T10:00:00Z', endTime: '2026-12-08T10:00:00Z' };
    await queries.invalidateQueries();
    await settle();

    expect(pick<HTMLInputElement>('#vacation-start').value).toBe('2026-11-01T10:00');
  });

  it('takes the new vacation window when nothing was typed', async () => {
    await show(SchedulePanel);

    heldVacation.window = { startTime: '2026-12-01T10:00:00Z', endTime: '2026-12-08T10:00:00Z' };
    await queries.invalidateQueries();
    await settle();

    expect(pick<HTMLInputElement>('#vacation-start').value).toBe(toLocalInput('2026-12-01T10:00:00Z'));
  });

  // Owner 2026-11-19: Save stays in view. Save vacation shows only while a change waits, so it is primary at once.
  it('keeps Save vacation in a sticky footer, primary while the vacation change waits', async () => {
    await show(SchedulePanel);
    await press('[data-slot="setting-row"] button[role="switch"]');

    const save = pick<HTMLButtonElement>('[data-vacation-save]');
    const footer = save.closest('footer');

    expect(footer?.classList.contains('sticky')).toBe(true);
    expect(footer?.classList.contains('bottom-0')).toBe(true);
    expect(save.dataset.variant).toBe('default');
  });

  // Stoney 2026-10-21 (his phone): the title got one word per line beside Weekly, Edit and Cancel.
  it('gives a segment title its own full-width line below md, with its buttons in one group under it', async () => {
    await show(SchedulePanel);

    const title = pick<HTMLElement>('[data-segment-title]');
    const actions = pick<HTMLElement>('[data-segment-actions]');

    expect(title.className).toContain('max-md:basis-full');

    const buttons = actions.querySelector('[data-segment-buttons]')!;

    expect(buttons.contains(pick('[data-segment-cancel]'))).toBe(true);
    expect(buttons.contains(pick('[data-segment-edit]'))).toBe(true);
    expect(buttons.contains(pick('[data-row-delete]'))).toBe(true);
  });
});

describe('the raid rules panel', () => {
  it('lines its fields up with the panel title: the body pads 16px, the same inset as the title', async () => {
    await show(RaidRulesPanel);

    const panel = pick('[data-slot=panel-card]');

    expect(panel.querySelector('header')!.classList.contains('px-4')).toBe(true);
    expect(panel.querySelector('header + div')!.classList.contains('p-4')).toBe(true);
  });

  // Owner 2026-11-19: Save sticks to the bottom of the scroll area and is primary only while a change waits.
  it('keeps Save in a sticky footer and turns it primary only while a change waits', async () => {
    await show(RaidRulesPanel);

    const footer = pick<HTMLButtonElement>('[data-raid-rules-save]').closest('footer');

    expect(footer?.classList.contains('sticky')).toBe(true);
    expect(footer?.classList.contains('bottom-0')).toBe(true);
    expect(pick<HTMLButtonElement>('[data-raid-rules-save]').dataset.variant).toBe('outline');

    await typeInto('#followed', '9');

    expect(pick<HTMLButtonElement>('[data-raid-rules-save]').dataset.variant).toBe('default');
  });

  it('saves the whole rule set with the edited weight and keeps Save off until a change', async () => {
    await show(RaidRulesPanel);

    expect(pick<HTMLButtonElement>('[data-raid-rules-save]').disabled).toBe(true);

    await typeInto('#followed', '9');
    expect(pick<HTMLButtonElement>('[data-raid-rules-save]').disabled).toBe(false);

    await press('[data-raid-rules-save]');

    expect(sent('PUT')[0]?.body).toEqual({ ...rules, followedWeight: 9 });
  });

  it('shows one translated line next to each field the server refused, and none beside the others', async () => {
    refusal.body = {
      status: 400,
      message: 'The weight for category must be between -50 and 50.',
      code: 'VALIDATION_FAILED',
      data: {
        problems: [
          {
            reason: 'weight-out-of-range',
            field: 'category',
            subject: 'Just Chatting',
            value: 60,
            limit: 50,
          },
          {
            reason: 'weight-out-of-range',
            field: 'followed',
            subject: '',
            value: 90,
            limit: 50,
          },
        ],
      },
    };

    await show(RaidRulesPanel);
    // Inside the box's own range, so the save reaches the server and the server's refusal is what shows.
    await typeInto('#followed', '90');
    await press('[data-raid-rules-save]');

    const lines = [...document.body.querySelectorAll('[data-raid-problem]')].map((line) => ({
      field: line.getAttribute('data-raid-problem'),
      text: line.textContent?.trim(),
    }));

    expect(lines).toEqual([
      { field: 'category', text: 'Points must stay between -50 and 50. Now: 60.' },
      { field: 'followed', text: 'Points must stay between -50 and 50. Now: 90.' },
    ]);

    expect(pick('[data-category-rule]').nextElementSibling?.getAttribute('data-raid-problem')).toBe('category');
    expect(pick('#followed').closest('.flex-wrap')?.querySelector('[data-raid-problem="followed"]')).not.toBeNull();
    expect(pick('#other-weight').closest('.flex-wrap')?.querySelector('[data-raid-problem]')).toBeNull();
  });

  // Owner 2026-10-18: "no autocomplete search? we know all the options up front".
  it('picks a preferred category from the Twitch search, not free text', async () => {
    await show(RaidRulesPanel);

    await typeInto('[data-category-rule] input', 'soft');
    await new Promise((done) => setTimeout(done, 400));
    await settle();

    const search = calls.find((call) => call.path.endsWith('/stream/categories'));

    expect(search?.query).toEqual({ query: 'soft' });

    await press('[data-category-rule] [data-category-result]');
    await press('[data-raid-rules-save]');

    expect(sent('PUT')[0]?.body).toEqual({
      ...rules,
      preferredCategories: [{ ...rules.preferredCategories[0], name: 'Software and Game Development' }],
    });
  });
});

describe('the commercial panel', () => {
  it('starts an ad with the chosen length in seconds', async () => {
    await show(CommercialPanel);

    const lengths = [...document.body.querySelectorAll<HTMLButtonElement>('[data-commercial-length]')];

    lengths[2]?.click();
    await settle();
    await press('[data-commercial-run]');

    expect(sent('POST')[0]?.path).toBe('/api/v{version}/channels/{channelId}/live-ops/ads/commercial');
    expect(sent('POST')[0]?.body).toEqual({ lengthSeconds: 90 });
  });

  it('holds Run ad off while the channel is offline, and says why', async () => {
    twitch.isLive = false;
    await show(CommercialPanel);

    expect(pick<HTMLButtonElement>('[data-commercial-run]').disabled).toBe(true);
    expect(document.body.textContent).toContain('You can run an ad only while you are live.');
  });

  it('holds Run ad off for a channel that is not Affiliate or Partner, and says why', async () => {
    twitch.broadcasterType = '';
    await show(CommercialPanel);

    expect(pick<HTMLButtonElement>('[data-commercial-run]').disabled).toBe(true);
    expect(document.body.textContent).toContain('Only Affiliates and Partners can run ads.');
  });
});

describe('what the person may change', () => {
  it('shows the schedule with no vacation Save, Add, Edit or Cancel without the schedule write key', async () => {
    access.held = [];
    await show(SchedulePanel);

    expect(document.body.querySelector('[data-segment-row]')).not.toBeNull();
    expect(document.body.querySelector('[data-vacation-save]')).toBeNull();
    expect(document.body.querySelector('[data-segment-add]')).toBeNull();
    expect(document.body.querySelector('[data-segment-edit]')).toBeNull();
    expect(document.body.querySelector('[data-segment-cancel]')).toBeNull();
    expect(document.body.querySelector('[data-row-delete]')).toBeNull();
  });

  it('shows the raid rules with no Save, Add or Remove button without the raids write key', async () => {
    access.held = [];
    await show(RaidRulesPanel);

    expect(document.body.querySelector('[data-category-rule]')).not.toBeNull();
    expect(document.body.querySelector('[data-raid-rules-save]')).toBeNull();
    expect(document.body.querySelectorAll('button')).toHaveLength(0);
  });

  it('shows no ad lengths and no Run button without the ads write key', async () => {
    access.held = [];
    await show(CommercialPanel);

    expect(document.body.querySelector('[data-commercial-run]')).toBeNull();
    expect(document.body.querySelector('[data-commercial-length]')).toBeNull();
  });
});

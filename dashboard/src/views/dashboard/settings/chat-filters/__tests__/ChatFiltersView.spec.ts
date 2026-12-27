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
import { DOMWrapper, flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { computed } from 'vue';
import { createMemoryHistory, createRouter } from 'vue-router';

import OptionSelect from '@/components/layout/OptionSelect.vue';
import TargetPicker from '@/components/layout/TargetPicker.vue';
import { i18n } from '@/i18n';
import type { PickedTarget } from '@/lib/bindingTarget';

import ChatFiltersView from '../ChatFiltersView.vue';
import en from '../i18n/en.json';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};
type Call = {
  method: string;
  path: string;
  body?: unknown;
  filterId?: string;
};

const listPath = '/api/v{version}/channels/{channelId}/moderation/chat-filters';
const onePath = `${listPath}/{filterId}`;
const testPath = `${listPath}/test`;

const calls = vi.hoisted(() => [] as Call[]);
const access = vi.hoisted(() => ({ write: true }));
const store = vi.hoisted(() => ({ filters: [] as Record<string, unknown>[] }));

const filter = (id: string, over: Record<string, unknown> = {}): Record<string, unknown> => ({
  id,
  filterType: 'Blocklist',
  name: `Filter ${id}`,
  pattern: null,
  terms: ['spoiler'],
  action: 'Delete',
  timeoutSeconds: null,
  exemptMinRoleLevel: 10,
  isEnabled: true,
  isCaseSensitive: false,
  matchCount: 7,
  createdAt: '2026-10-01T10:00:00Z',
  updatedAt: '2026-10-01T10:00:00Z',
  linkPolicy: null,
  ...over,
});

const ok = (data: unknown): Answer => ({ data: { data }, response: { ok: true, status: 200 } });

vi.mock('@/api/client', () => ({
  client: {
    use: (): undefined => undefined,
    GET: async (path: string): Promise<Answer> =>
      path === listPath
        ? ok(store.filters)
        : ok([]),
    POST: async (path: string, init: { body: unknown }): Promise<Answer> => {
      calls.push({
        method: 'POST',
        path,
        body: init.body,
      });

      return path === testPath
        ? ok({ isMatch: true, compileError: null })
        : ok(filter('new', init.body as Record<string, unknown>));
    },
    PUT: async (
      path: string,
      init: { body: Record<string, unknown>; params: { path: { filterId: string } } },
    ): Promise<Answer> => {
      calls.push({
        method: 'PUT',
        path,
        body: init.body,
        filterId: init.params.path.filterId,
      });

      store.filters = store.filters.map((row) =>
        row.id === init.params.path.filterId
          ? { ...row, ...init.body }
          : row);

      return ok(null);
    },
    DELETE: async (
      path: string,
      init: { params: { path: { filterId: string } } },
    ): Promise<Answer> => {
      calls.push({
        method: 'DELETE',
        path,
        filterId: init.params.path.filterId,
      });

      store.filters = store.filters.filter((row) => row.id !== init.params.path.filterId);

      return { response: { ok: true, status: 204 } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: computed(() => 'c1') }),
}));

vi.mock('@/composables/useCan', () => ({
  useCan: () => ({ can: (key: string) => key !== 'moderation:filter:write' || access.write }),
}));

let wrapper: VueWrapper | undefined;

// The new-filter dialog and the confirm render outside the page, so everything is looked up in the whole document.
const ui = new DOMWrapper(document.body);

async function open(): Promise<VueWrapper> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/app/settings/chat-filters', component: { template: '<div />' } }],
  });

  await router.push('/app/settings/chat-filters');

  wrapper = mount(ChatFiltersView, {
    attachTo: document.body,
    global: { plugins: [i18n, createPinia(), router, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await flushPromises();

  return wrapper;
}

type Found = Omit<DOMWrapper<Element>, 'exists'>;

const rowOf = (name: string): Found => ui.get(`[data-filter-name="${name}"]`);

// The switch sits beside the row's button, in their shared parent.
const besideRow = (name: string): DOMWrapper<Element> =>
  new DOMWrapper(rowOf(name).element.parentElement!);

async function click(target: Found): Promise<void> {
  await target.trigger('click');
  await flushPromises();
}

const createNew = (): Promise<void> => click(ui.get('[data-new-filter]'));
const submitNew = (): Promise<void> => click(ui.get('[data-form-action]'));
const save = (): Promise<void> => click(ui.get('[data-editor-save]'));

// The last match is the one opened most recently: a dialog opens after an editor that stays open.
const pick = (page: VueWrapper, field: string, value: string): void => {
  const select = page
    .findAllComponents(OptionSelect)
    .filter((candidate) => candidate.element.matches(`[data-field="${field}"]`) ||
      candidate.find(`[data-field="${field}"]`).exists())
    .at(-1);

  select?.vm.$emit('update:modelValue', value);
};

beforeEach(() => {
  i18n.global.mergeLocaleMessage('en', en);
  access.write = true;
  calls.length = 0;

  store.filters = [filter('f1'), filter('f2', {
    isEnabled: false,
    filterType: 'Regex',
    pattern: 'x+',
  })];
});

afterEach(() => {
  wrapper?.unmount();
  document.body.innerHTML = '';
  vi.clearAllMocks();
});

describe('ChatFiltersView', () => {
  it('lists each filter with its type, action and match count', async () => {
    await open();

    expect(rowOf('Filter f1').text()).toContain('Blocked terms');
    expect(rowOf('Filter f1').text()).toContain('Delete the message');
    expect(rowOf('Filter f1').text()).toContain('7 matches');
    expect(ui.findAll('[data-filter-row]')).toHaveLength(2);
  });

  it('lists the filters in the order the bot checks them, oldest first', async () => {
    store.filters = [
      filter('late', { createdAt: '2026-10-03T10:00:00Z' }),
      filter('early', { createdAt: '2026-10-02T10:00:00Z' }),
    ];

    await open();

    expect(ui.findAll('[data-filter-row]').map((row) => row.attributes('data-filter-name')))
      .toEqual(['Filter early', 'Filter late']);
  });

  it('locks the type of a saved filter and leaves it open for a new one', async () => {
    const page = await open();
    const locked = (): unknown[] =>
      page
        .findAllComponents(OptionSelect)
        .filter((select) => select.find('[data-field="filterType"]').exists() ||
          select.element.matches('[data-field="filterType"]'))
        .map((select) => select.props('disabled'));

    await click(rowOf('Filter f1'));
    expect(locked()).toEqual([true]);

    await createNew();
    expect(locked()).toEqual([true, false]);
  });

  it('offers only the exempt floors that change who is filtered, and a stored one', async () => {
    store.filters = [filter('f1', { exemptMinRoleLevel: 40 })];
    const page = await open();
    const offered = (): unknown =>
      page
        .findAllComponents(OptionSelect)
        .filter((select) => select.element.matches('[data-field="exemptRung"]') ||
          select.find('[data-field="exemptRung"]').exists())
        .at(-1)
        ?.props('options')
        .map((option: { value: string }) => option.value);

    await click(rowOf('Filter f1'));

    expect(offered()).toEqual([
      'Subscriber',
      'Vip',
      'Moderator',
      'Broadcaster',
    ]);

    await createNew();

    expect(offered()).toEqual([
      'Subscriber',
      'Vip',
      'Moderator',
    ]);
  });

  it('switches a filter on through a one-field update', async () => {
    await open();
    await click(besideRow('Filter f2').get('[role="switch"]'));

    expect(calls).toEqual([{
      method: 'PUT',
      path: onePath,
      body: { isEnabled: true },
      filterId: 'f2',
    }]);

    expect(besideRow('Filter f2').get('[role="switch"]').attributes('data-state')).toBe('checked');
  });

  it('keeps what is typed and the new state when an open filter is switched, then saved', async () => {
    await open();
    await click(rowOf('Filter f2'));
    await ui.get('[data-field="pattern"]').setValue('y+');
    await click(ui.get('[data-filter-editor] [role="switch"]'));
    await save();

    expect(calls.map((call) => call.body)).toEqual([
      { isEnabled: true },
      expect.objectContaining({ pattern: 'y+', isEnabled: true }),
    ]);
  });

  it('sends the picked exempt role as its level on update and on create', async () => {
    const page = await open();

    await click(rowOf('Filter f1'));
    pick(page, 'exemptRung', 'Vip');
    await flushPromises();
    await save();

    expect(calls.map((call) => call.body)).toEqual([
      expect.objectContaining({ exemptMinRoleLevel: 4 }),
    ]);

    calls.length = 0;
    await createNew();
    await ui.get('[role="dialog"] [data-field="name"]').setValue('Subs spared');
    await ui.get('[role="dialog"] [data-field="terms"]').setValue('spoiler');
    pick(page, 'exemptRung', 'Subscriber');
    await flushPromises();
    await submitNew();

    expect(calls.map((call) => call.body)).toEqual([
      expect.objectContaining({ exemptMinRoleLevel: 2 }),
    ]);
  });

  it('removes a filter only after the confirm and shows the shorter list', async () => {
    await open();
    await click(rowOf('Filter f1'));
    await click(ui.get('[data-editor-delete]'));
    expect(calls).toEqual([]);

    await click(ui.get('[data-confirm-action]'));

    expect(calls).toEqual([{
      method: 'DELETE',
      path: onePath,
      filterId: 'f1',
    }]);

    expect(ui.findAll('[data-filter-row]').map((row) => row.attributes('data-filter-name')))
      .toEqual(['Filter f2']);
  });

  it('creates a blocklist filter with the terms one per line and the moderator floor by default', async () => {
    await open();
    await createNew();
    await ui.get('[data-field="name"]').setValue('  No spoilers  ');
    await ui.get('[data-field="terms"]').setValue('spoiler\n\n  leak  \nspoiler');
    await submitNew();

    expect(calls).toEqual([
      {
        method: 'POST',
        path: listPath,
        body: {
          filterType: 'Blocklist',
          name: 'No spoilers',
          action: 'Delete',
          pattern: null,
          terms: ['spoiler', 'leak'],
          linkPolicy: null,
          timeoutSeconds: null,
          exemptMinRoleLevel: 10,
          isEnabled: true,
          isCaseSensitive: false,
        },
      },
    ]);
  });

  it('refuses a filter with no name or no terms before it reaches the bot', async () => {
    await open();
    await createNew();
    expect(ui.text()).not.toContain('Give the filter a name.');

    await submitNew();

    expect(calls).toEqual([]);
    expect(ui.text()).toContain('Give the filter a name.');
    expect(ui.text()).toContain('Add at least one term.');
  });

  it('sends a timeout length only with a timeout action and a link policy only for a link filter', async () => {
    const page = await open();

    await createNew();
    await ui.get('[data-field="name"]').setValue('Links');
    pick(page, 'filterType', 'LinkPolicy');
    pick(page, 'action', 'Timeout');
    await flushPromises();
    await ui.get('[data-field="allowedDomains"]').setValue('twitch.tv');
    await submitNew();

    expect(calls[0]?.body).toMatchObject({
      filterType: 'LinkPolicy',
      action: 'Timeout',
      timeoutSeconds: 600,
      pattern: null,
      terms: null,
      linkPolicy: { allowedDomains: ['twitch.tv'], matchBareDomains: true },
    });
  });

  it('names an emptied field of an open filter and does not save it', async () => {
    await open();
    await click(rowOf('Filter f2'));
    await ui.get('[data-field="pattern"]').setValue('');
    await save();

    expect(ui.get('[data-filter-editor]').text()).toContain('Enter a pattern.');
    expect(calls).toEqual([]);
  });

  it('opens a filter for editing with its stored values and saves it by id', async () => {
    await open();
    await click(rowOf('Filter f2'));
    expect((ui.get('[data-field="pattern"]').element as HTMLInputElement).value).toBe('x+');

    await ui.get('[data-field="pattern"]').setValue('y+');
    await save();

    expect(calls).toEqual([
      expect.objectContaining({
        method: 'PUT',
        path: onePath,
        filterId: 'f2',
        body: expect.objectContaining({ pattern: 'y+' }),
      }),
    ]);
  });

  it('tries a sample message against the filter without saving it', async () => {
    await open();
    await createNew();
    await ui.get('[data-field="terms"]').setValue('spoiler');
    await ui.get('[data-field="sample"]').setValue('a spoiler here');
    await click(ui.get('[data-action="try"]'));

    expect(calls).toEqual([
      {
        method: 'POST',
        path: testPath,
        body: {
          filterType: 'Blocklist',
          pattern: null,
          terms: ['spoiler'],
          linkPolicy: null,
          sampleMessage: 'a spoiler here',
          isCaseSensitive: false,
        },
      },
    ]);

    expect(ui.get('[data-verdict]').text()).toBe('This message would match.');
  });

  it('saves the picked also-run target beside the moderation action', async () => {
    const page = await open();
    const command: PickedTarget = { kind: 'command', id: 'cmd-1' };

    await createNew();
    await ui.get('[data-field="name"]').setValue('No spoilers');
    await ui.get('[data-field="terms"]').setValue('spoiler');
    page.getComponent(TargetPicker).vm.$emit('update:target', command);
    await flushPromises();
    await submitNew();

    expect(calls[0]?.body).toMatchObject({
      action: 'Delete',
      target: { kind: 0, id: 'cmd-1' },
    });
  });

  it('shows the saved target when a filter is reopened and sends no target while it is unchanged', async () => {
    store.filters = [filter('f1', { target: { kind: 0, id: 'cmd-1' } })];
    const page = await open();

    await click(rowOf('Filter f1'));

    expect(page.getComponent(TargetPicker).props('target')).toEqual({
      kind: 'command',
      id: 'cmd-1',
    });

    await ui.get('[data-field="terms"]').setValue('spoiler\nleak');
    await save();

    expect(calls[0]?.body).not.toHaveProperty('target');
  });

  it('clears the saved target when it is emptied in the editor', async () => {
    store.filters = [filter('f1', { target: { kind: 0, id: 'cmd-1' } })];
    const page = await open();

    await click(rowOf('Filter f1'));
    page.getComponent(TargetPicker).vm.$emit('update:target', null);
    await flushPromises();
    await save();

    expect(calls[0]?.body).toMatchObject({ target: { kind: 1, id: '' } });
  });

  it('is read-only without the write action', async () => {
    access.write = false;

    await open();
    await click(rowOf('Filter f1'));

    expect(ui.find('[data-new-filter]').exists()).toBe(false);
    expect(ui.find('[data-editor-save]').exists()).toBe(false);
    expect(ui.find('[data-editor-delete]').exists()).toBe(false);
    expect(ui.find('[data-action="try"]').exists()).toBe(false);
    expect(besideRow('Filter f1').find('[role="switch"]').exists()).toBe(false);
    expect(besideRow('Filter f1').text()).toContain('On');
    expect(besideRow('Filter f2').text()).toContain('Off');
  });
});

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

import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createMemoryHistory, createRouter, createWebHistory, type Router, type RouterHistory } from 'vue-router';

import { position, pressBack } from '@/__tests__/backHistory';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import { i18n } from '@/i18n';
import { settingsNav } from '@/layouts/dashboard/settingsNavigation';
import { merge } from '@/lib/array';

import { dashboardSettingsRoutes } from '../../route';
import OptionSelect, { type Option } from '../components/OptionSelect.vue';
import { actionNameSlug } from '../actionArea';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';
import PermissionsView from '../PermissionsView.vue';

type Body = Record<string, unknown>;
type Call = {
  method: string;
  path: string;
  body?: Body;
  params?: Body;
};
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const calls: Call[] = [];

const page = (data: unknown): Answer => ({
  data: { data, hasMore: false },
  response: { status: 200, ok: true },
});

const members = [
  {
    id: 'm1',
    userId: 'u-mod',
    username: 'modmary',
    platform: 'twitch',
    role: 0,
    isOwner: false,
  },
  {
    id: 'm2',
    userId: 'u-owner',
    username: 'ownerolly',
    platform: 'twitch',
    role: 3,
    isOwner: true,
  },
  {
    id: 'm3',
    userId: 'u-stale',
    username: 'stalesam',
    platform: 'kick',
    role: 3,
    isOwner: false,
  },
];

const matrix = [
  {
    actionKey: 'chat.timeout',
    plane: 1,
    description: 'Time a viewer out',
    floorLevel: 10,
    floorTier: 1,
    isGrantableViaPermit: false,
    overrideLevel: 20,
    effectiveLevel: 20,
  },
  {
    actionKey: 'chat.permit-link',
    plane: 0,
    description: 'Allow one link',
    floorLevel: 0,
    floorTier: 2,
    isGrantableViaPermit: true,
    overrideLevel: null,
    effectiveLevel: 10,
  },
  {
    actionKey: 'obs:control',
    plane: 1,
    description: 'Control OBS',
    floorLevel: 30,
    floorTier: 3,
    isGrantableViaPermit: true,
    overrideLevel: null,
    effectiveLevel: 30,
  },
  {
    actionKey: 'bot:manager:author',
    plane: 1,
    description: 'Bot manager',
    floorLevel: 40,
    floorTier: 3,
    isGrantableViaPermit: true,
    overrideLevel: null,
    effectiveLevel: 40,
  },
  {
    actionKey: 'chat:unknown',
    plane: 0,
    description: null,
    floorLevel: 0,
    floorTier: 2,
    isGrantableViaPermit: false,
    overrideLevel: null,
    effectiveLevel: 0,
  },
];

const capabilityGrant = (
  id: string,
  userId: string,
  username: string,
  capabilityActionKey: string,
  expiresAt: string | null = null,
) => ({
  id,
  userId,
  username,
  grantType: 1,
  grantedRole: null,
  capabilityActionKey,
  expiresAt,
  grantedByUserId: 'u-owner',
  createdAt: '2026-12-20T10:00:00Z',
});

const vipGrant = capabilityGrant('g1', 'u-vip', 'vipvic', 'chat.permit-link');

// Each test starts from the one grant above; a revoke in an earlier test does not carry over.
const grants: Record<string, unknown>[] = [];

// The search finds a person by their id on a platform; a role or a capability is stored under the bot's own id, 'u-new'.
const found = [
  {
    platform: 'kick',
    id: '44322889',
    label: 'newbie',
    subLabel: 'seen in chat',
    inChannel: true,
  },
];

const withheld = new Set<string>();

// People one test adds to the team above, and whether the bot refuses a new role.
const extraMembers: Body[] = [];
let refusesRole = false;

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (action: string) => !withheld.has(action) }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: { params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'GET',
        path,
        params: options?.params,
      });

      if (path.endsWith('/action-permissions'))
        return page(matrix);

      if (path.endsWith('/permits'))
        return page(structuredClone(grants));

      if (path.endsWith('/chat/viewer/users/{userId}/profile'))
        return page({ internalUserId: 'u-new' });

      if (path.endsWith('/community/search'))
        return page(found);

      return page(merge(members, extraMembers));
    },
    POST: async (path: string, options: { body?: Body; params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'POST',
        path,
        body: options.body,
        params: options.params,
      });

      if (path.endsWith('/permits/capability')) {
        const { userId, actionKey, expiresAt } = options.body as {
          userId: string;
          actionKey: string;
          expiresAt?: string;
        };

        grants.push(capabilityGrant(`g${grants.length + 1}`, userId, 'newbie', actionKey, expiresAt));
      }

      return { response: { status: 200, ok: true } };
    },
    PUT: async (path: string, options: { body?: Body; params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'PUT',
        path,
        body: options.body,
        params: options.params,
      });

      if (refusesRole)
        return { error: { detail: 'Not allowed.' }, response: { status: 403, ok: false } };

      return { response: { status: 200, ok: true } };
    },
    DELETE: async (path: string, options: { params?: Body }): Promise<Answer> => {
      calls.push({
        method: 'DELETE',
        path,
        params: options.params,
      });

      const query = options.params?.query as Body | undefined;
      const at = grants.findIndex((row) => row.capabilityActionKey === query?.actionKeyOrRole);

      if (path.endsWith('/permits/{userId}') && at >= 0) {
        grants.splice(at, 1);
      }

      return { response: { status: 204, ok: true } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  calls.length = 0;
  withheld.clear();
  extraMembers.length = 0;
  refusesRole = false;
  grants.splice(0, grants.length, structuredClone(vipGrant));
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

let router: Router;

// The page opens on the tab (and area) in the address, as a link or the Back button would land on it.
async function open(
  view?: string,
  area?: string,
  history: RouterHistory = createMemoryHistory(),
  before?: string,
): Promise<VueWrapper> {
  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  router = createRouter({
    history,
    routes: [
      { path: '/app/settings/permissions', component: PermissionsView },
      { path: '/home', component: { template: '<div />' } },
    ],
  });

  if (before) {
    await router.push(before);
  }

  await router.push({ path: '/app/settings/permissions', query: { view, area } });
  await router.isReady();

  mounted = mount(PermissionsView, {
    attachTo: document.body,
    global: { plugins: [i18n, router, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();

  return mounted;
}

const texts = (selector: string): string[] =>
  [...document.body.querySelectorAll(selector)].map((el) =>
    (el.textContent ?? '').replace(/\s+/g, ' ').trim());

const q = <T extends Element>(selector: string): T => document.body.querySelector<T>(selector) as T;

async function click(el: HTMLElement): Promise<void> {
  el.click();
  await settle();
}

async function type(el: HTMLInputElement, value: string): Promise<void> {
  el.value = value;
  el.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

const callTo = (method: string, suffix: string): Call | undefined =>
  calls.find((call) => call.method === method && call.path.endsWith(suffix));

const countOf = (method: string, suffix: string): number =>
  calls.filter((call) => call.method === method && call.path.endsWith(suffix)).length;

function selectLabeled(wrapper: VueWrapper, label: string) {
  const found = wrapper
    .findAllComponents(OptionSelect)
    .find((select) => select.props('label') === label);

  expect(found, `no select labeled ${label}`).toBeDefined();

  return found!;
}

const rowOf = (name: string): HTMLElement =>
  q(`[data-member="${name}"]`).parentElement as HTMLElement;

const removeOf = (name: string): HTMLElement =>
  rowOf(name).querySelector('[data-member-remove]') as HTMLElement;

describe('Permissions', () => {
  // Every row wraps at the same panel width, never by name length, so the rows never form a staircase: the name
  // part has a fixed basis and cuts a long name with an ellipsis (the real layout: e2e/summary-row-fit.spec.ts).
  it('keeps every team row in one layout: name, role select and remove on one line, a long name cut with an ellipsis, never a staircase', async () => {
    await open();

    const row = rowOf('modmary');
    const trailing = row.querySelector('[data-slot="summary-row-trailing"]');
    const body = q('[data-member="modmary"]');
    const title = body.querySelector('[data-slot="summary-row-title"]');

    expect(body.getAttribute('data-slot')).toBe('summary-row-body');
    // A row that cuts its name asks for 24 at least and 24 at most, whatever the name, so all rows wrap together.
    expect(body.querySelector('[data-slot="summary-row-text"]')?.className).toContain('min-w-24');
    expect(body.querySelector('[data-slot="summary-row-room"]')?.className).toContain('max-w-24');
    expect(title?.className).toContain('truncate');
    expect(trailing?.querySelector('[data-member-role]')).not.toBeNull();
    expect(trailing?.querySelector('[data-member-remove]')).not.toBeNull();
    expect(q('[data-member="modmary"]').querySelector('[data-member-role]')).toBeNull();
  });

  it('lines the Team add row and the Actions group labels up with their panel title', async () => {
    await open();

    const team = q('[data-panel="team-roles"]');
    const addRow = team.querySelector('[data-member-add]')!.closest('.flex-wrap')!;

    expect(team.querySelector('header + div')!.classList.contains('p-2')).toBe(true);
    expect(addRow.classList.contains('px-2')).toBe(true);
  });

  it('shows each person with the role name, never a number, and locks the broadcaster', async () => {
    await open();

    expect(rowOf('modmary').textContent).toContain('Moderator');
    expect(rowOf('ownerolly').textContent).toContain('Broadcaster');
    expect(rowOf('ownerolly').textContent).not.toMatch(/\d/);
    expect(removeOf('ownerolly').hasAttribute('disabled')).toBe(true);
    expect(removeOf('modmary').hasAttribute('disabled')).toBe(false);
  });

  it('locks only the real owner: a stored Broadcaster label on someone else stays editable', async () => {
    const wrapper = await open();

    expect(removeOf('stalesam').hasAttribute('disabled')).toBe(false);
    expect(selectLabeled(wrapper, 'Role of stalesam (Kick)').props('disabled')).toBe(false);
    expect(selectLabeled(wrapper, 'Role of ownerolly (Twitch)').props('disabled')).toBe(true);
  });

  it('changes a role with a PUT of the person and the role index, then reloads the team', async () => {
    const wrapper = await open();
    const reads = countOf('GET', '/roles');

    selectLabeled(wrapper, 'Role of modmary (Twitch)').vm.$emit('update:modelValue', 'LeadModerator');
    await settle();

    const sent = callTo('PUT', '/roles');

    expect(sent?.body).toEqual({ userId: 'u-mod', role: 1 });
    expect(countOf('GET', '/roles')).toBe(reads + 1);
  });

  it('adds the picked person to the team under the id the bot stores people by', async () => {
    await open();
    await type(q<HTMLInputElement>('[data-panel="team-roles"] [data-person-search]'), 'newb');
    await click(q('[data-person-option]'));
    await click(q('[data-panel="team-roles"] [data-member-add]'));

    expect(callTo('GET', '/chat/viewer/users/{userId}/profile')?.params).toMatchObject({
      path: { userId: '44322889' },
      query: { platform: 'kick' },
    });

    expect(callTo('PUT', '/roles')?.body).toEqual({ userId: 'u-new', role: 0 });
  });

  it('keeps the picked person when the bot refuses the add, so a second press adds them', async () => {
    refusesRole = true;
    await open();
    await type(q<HTMLInputElement>('[data-panel="team-roles"] [data-person-search]'), 'newb');
    await click(q('[data-person-option]'));
    await click(q('[data-panel="team-roles"] [data-member-add]'));

    expect(q('[data-panel="team-roles"] [data-person-picked]').textContent).toContain('newbie');

    refusesRole = false;
    await click(q('[data-panel="team-roles"] [data-member-add]'));

    expect(countOf('PUT', '/roles')).toBe(2);
    expect(document.body.querySelector('[data-panel="team-roles"] [data-person-picked]')).toBeNull();
  });

  it('removes a person from the team with a DELETE of their id, only after the confirm', async () => {
    await open();
    await click(removeOf('modmary'));

    expect(callTo('DELETE', '/roles/{userId}')).toBeUndefined();

    await click(q('[data-confirm-action]'));

    expect(callTo('DELETE', '/roles/{userId}')?.params).toMatchObject({
      path: { userId: 'u-mod' },
    });
  });

  it('names the platform in the question when two people on the team share a name', async () => {
    extraMembers.push({
      id: 'm4',
      userId: 'u-kick-mod',
      username: 'ModMary',
      platform: 'kick',
      role: 0,
      isOwner: false,
    });

    await open();
    await click(removeOf('ModMary'));

    expect(q('[role="alertdialog"]').textContent).toContain('ModMary (Kick)');

    await click(q('[data-confirm-action]'));

    expect(callTo('DELETE', '/roles/{userId}')?.params).toMatchObject({
      path: { userId: 'u-kick-mod' },
    });
  });

  it('sends the ladder value of the picked role and offers nothing below the floor', async () => {
    const wrapper = await open('actions', 'chat');
    const options: readonly Option[] = selectLabeled(wrapper, 'Lowest role for Time a viewer out').props(
      'options',
    );

    expect(options.find((option) => option.value === 'Everyone')?.disabled).toBe(true);
    expect(options.find((option) => option.value === 'Moderator')?.disabled).toBe(false);

    selectLabeled(wrapper, 'Lowest role for Allow one link').vm.$emit(
      'update:modelValue',
      'LeadModerator',
    );

    await settle();

    const sent = callTo('PUT', '/action-permissions/{actionKey}');

    expect(sent?.params).toMatchObject({ path: { actionKey: 'chat.permit-link' } });
    expect(sent?.body).toEqual({ level: 20 });
  });

  it('resets only an action that has an override, with a DELETE of its key', async () => {
    await open('actions', 'chat');

    expect(
      document.body.querySelector('[data-action="chat.permit-link"] [data-action-reset]'),
    ).toBeNull();

    expect(
      document.body.querySelector('[data-action="chat.timeout"] [data-action-reset]'),
    ).not.toBeNull();

    await click(q('[data-action="chat.timeout"] [data-action-reset]'));

    expect(callTo('DELETE', '/action-permissions/{actionKey}')?.params).toMatchObject({
      path: { actionKey: 'chat.timeout' },
    });
  });

  it('gives a capability to the picked person and lists only grantable actions', async () => {
    const wrapper = await open('capabilities');
    const panel = q('[data-panel="person-grants"]');
    const capability: readonly Option[] = selectLabeled(wrapper, 'Capability').props('options');

    // Stoney 2026-10-22: "capabilities need to be organized by type". One section per area, in name order.
    expect(capability.map((option) => [option.group, option.value])).toEqual([
      ['Bot manager', 'bot:manager:author'],
      ['Chat', 'chat.permit-link'],
      ['OBS', 'obs:control'],
    ]);

    expect(panel.querySelector('[data-grant-add]')?.hasAttribute('disabled')).toBe(true);

    await type(
      panel.querySelector<HTMLInputElement>('[data-person-search]') as HTMLInputElement,
      'newb',
    );

    // Stoney 2026-10-22: a name typed here showed nothing. The card clips what it holds, so the list opens outside it.
    expect(panel.querySelector('[data-person-option]')).toBeNull();
    expect(q('[data-person-option]')).not.toBeNull();

    await click(q('[data-person-option]'));

    selectLabeled(wrapper, 'Capability').vm.$emit('update:modelValue', 'chat.permit-link');
    await settle();
    await click(q('[data-panel="person-grants"] [data-grant-add]'));

    expect(callTo('GET', '/chat/viewer/users/{userId}/profile')?.params).toMatchObject({
      path: { userId: '44322889' },
    });

    expect(callTo('POST', '/permits/capability')?.body).toEqual({
      userId: 'u-new',
      actionKey: 'chat.permit-link',
    });

    expect(q('[data-grant="u-new:chat.permit-link"]').textContent).toContain('newbie');
  });

  it('lets a person who may hand out capabilities do so, and nobody who only manages the team', async () => {
    withheld.add('roles:manage');
    await open('capabilities');

    expect(document.body.querySelector('[data-grant-add]')).not.toBeNull();
    expect(document.body.querySelector('[data-grant-revoke]')).not.toBeNull();

    mounted?.unmount();
    withheld.clear();
    withheld.add('permit:issue');
    await open('capabilities');

    expect(document.body.querySelector('[data-grant-add]')).toBeNull();
    expect(document.body.querySelector('[data-grant-revoke]')).toBeNull();
  });

  it('shows one row for a capability given twice, and none for a role given for a while', async () => {
    grants.push(
      capabilityGrant('g2', 'u-vip', 'vipvic', 'chat.permit-link'),
      {
        ...vipGrant,
        id: 'g3',
        grantType: 0,
        grantedRole: 0,
        capabilityActionKey: null,
      },
    );

    await open('capabilities');

    expect(document.body.querySelectorAll('[data-panel="person-grants"] [data-grant]')).toHaveLength(1);
    expect(texts('[role="tab"]')).toContain('Per person 1');
  });

  it('names the two sensitive grants in plain words in the picker, never the raw key', async () => {
    const wrapper = await open('capabilities');
    const capability: readonly Option[] = selectLabeled(wrapper, 'Capability').props('options');
    const labels = Object.fromEntries(capability.map((option) => [option.value, option.label]));

    expect(labels['obs:control']).toBe('OBS control');
    expect(labels['bot:manager:author']).toBe('Bot manager');
  });

  it('names every other capability in plain words too, in the picker and on the row', async () => {
    const wrapper = await open('capabilities');
    const capability: readonly Option[] = selectLabeled(wrapper, 'Capability').props('options');

    expect(capability.find((option) => option.value === 'chat.permit-link')?.label).toBe('Allow one link');
    expect(q('[data-grant="u-vip:chat.permit-link"]').textContent).toContain('Allow one link');
    expect(q('[data-grant="u-vip:chat.permit-link"]').textContent).not.toContain('chat.permit-link');
  });

  async function pick(wrapper: VueWrapper, permission: string): Promise<void> {
    await type(q<HTMLInputElement>('[data-panel="person-grants"] [data-person-search]'), 'newb');
    await click(q('[data-person-option]'));
    selectLabeled(wrapper, 'Capability').vm.$emit('update:modelValue', permission);
    await settle();
    await click(q('[data-panel="person-grants"] [data-grant-add]'));
  }

  const endOf = (grantRow: string): string | null | undefined =>
    q(`[data-grant="${grantRow}"]`).querySelector('time')?.getAttribute('datetime');

  it('sends the picked end of a capability, shows it on the row and empties the field', async () => {
    const wrapper = await open('capabilities');
    const end = q<HTMLInputElement>('[data-grant-end]');
    const picked = new Date('2030-01-02T15:30').toISOString();

    await type(end, '2030-01-02T15:30');
    await pick(wrapper, 'chat.permit-link');

    expect(callTo('POST', '/permits/capability')?.body).toEqual({
      userId: 'u-new',
      actionKey: 'chat.permit-link',
      expiresAt: picked,
    });

    expect(endOf('u-new:chat.permit-link')).toBe(picked);
    expect(end.value).toBe('');
  });

  it('gives a capability without an end unless one is picked, and shows no end on it', async () => {
    const wrapper = await open('capabilities');

    expect(q<HTMLInputElement>('[data-grant-end]').value).toBe('');

    await pick(wrapper, 'chat.permit-link');

    expect(callTo('POST', '/permits/capability')?.body?.expiresAt).toBeUndefined();
    expect(endOf('u-new:chat.permit-link')).toBeUndefined();
  });

  it('gives nothing while the picked end is in the past, and says why', async () => {
    await open('capabilities');
    await type(q<HTMLInputElement>('[data-grant-end]'), '2020-01-02T15:30');
    await type(q<HTMLInputElement>('[data-panel="person-grants"] [data-person-search]'), 'newb');
    await click(q('[data-person-option]'));

    expect(q('[data-grant-add]').hasAttribute('disabled')).toBe(true);
    expect(q('[data-panel="person-grants"]').textContent).toContain('Pick an end in the future');
  });

  it('shows the longest end of a capability given twice', async () => {
    grants.push(
      capabilityGrant('g2', 'u-two', 'twice', 'obs:control', '2030-05-01T10:00:00.000Z'),
      capabilityGrant('g3', 'u-two', 'twice', 'obs:control', '2030-02-01T10:00:00.000Z'),
      capabilityGrant('g4', 'u-vip', 'vipvic', 'chat.permit-link', '2030-03-01T10:00:00.000Z'),
    );

    await open('capabilities');

    expect(endOf('u-two:obs:control')).toBe('2030-05-01T10:00:00.000Z');
    expect(endOf('u-vip:chat.permit-link')).toBeUndefined();
  });

  it('shows what OBS control lets the person do and sends nothing until confirmed', async () => {
    const wrapper = await open('capabilities');

    await pick(wrapper, 'obs:control');

    expect(callTo('POST', '/permits/capability')).toBeUndefined();
    expect(document.body.textContent).toContain('switch scenes');

    await click(q('[data-confirm-action]'));

    expect(callTo('POST', '/permits/capability')?.body).toEqual({
      userId: 'u-new',
      actionKey: 'obs:control',
    });

    expect(q('[data-grant="u-new:obs:control"]').textContent).toContain('newbie');
  });

  it('sends nothing when the OBS control confirm is canceled', async () => {
    const wrapper = await open('capabilities');

    await pick(wrapper, 'obs:control');
    await click(q('[role="alertdialog"] button:not([data-confirm-action])'));

    expect(callTo('POST', '/permits/capability')).toBeUndefined();
  });

  it('makes a person a Bot manager after a confirm that says what the role cannot do', async () => {
    const wrapper = await open('capabilities');

    await pick(wrapper, 'bot:manager:author');

    expect(callTo('POST', '/permits/capability')).toBeUndefined();
    expect(document.body.textContent).toContain('cannot moderate');

    await click(q('[data-confirm-action]'));

    expect(callTo('POST', '/permits/capability')?.body).toEqual({
      userId: 'u-new',
      actionKey: 'bot:manager:author',
    });

    expect(q('[data-grant="u-new:bot:manager:author"]').textContent).toContain('Bot manager');
  });

  it('revokes OBS control and the Bot manager role with the key in the query and drops the row', async () => {
    grants.push(
      capabilityGrant('g8', 'u-obs', 'obsollie', 'obs:control'),
      capabilityGrant('g9', 'u-bm', 'bammy', 'bot:manager:author'),
    );

    await open('capabilities');
    await click(q('[data-grant="u-obs:obs:control"] [data-grant-revoke] [data-row-delete]'));

    expect(callTo('DELETE', '/permits/{userId}')).toBeUndefined();

    await click(q('[data-confirm-action]'));

    expect(callTo('DELETE', '/permits/{userId}')?.params).toMatchObject({
      path: { userId: 'u-obs' },
      query: { actionKeyOrRole: 'obs:control' },
    });

    expect(document.body.querySelector('[data-grant="u-obs:obs:control"]')).toBeNull();
    expect(q('[data-grant="u-bm:bot:manager:author"]').textContent).toContain('Bot manager');

    await click(q('[data-grant="u-bm:bot:manager:author"] [data-grant-revoke] [data-row-delete]'));
    await click(q('[data-confirm-action]'));

    expect(document.body.querySelector('[data-grant="u-bm:bot:manager:author"]')).toBeNull();
  });

  it('sorts the grants by person, then by the capability they carry', async () => {
    window.localStorage.clear();

    grants.push(capabilityGrant('g7', 'u-obs', 'aaron', 'obs:control'));

    await open('capabilities');

    const order = (): string[] =>
      [...document.body.querySelectorAll('[data-panel="person-grants"] [data-grant]')].map((el) =>
        el.getAttribute('data-grant') ?? '');

    const choose = async (label: string): Promise<void> => {
      const segment = [...document.body.querySelectorAll<HTMLElement>(
        '[data-panel="person-grants"] [data-list-sort] [data-segmented] button',
      )].find((button) => button.textContent?.trim() === label);

      await click(segment as HTMLElement);
    };

    // aaron (OBS control) before vipvic (Allow one link) by person; Allow one link before OBS control by capability.
    expect(order()).toEqual(['u-obs:obs:control', 'u-vip:chat.permit-link']);

    await choose('Capability');

    expect(order()).toEqual(['u-vip:chat.permit-link', 'u-obs:obs:control']);
  });

  it('takes a capability away with its key in the query', async () => {
    await open('capabilities');
    await click(q('[data-grant="u-vip:chat.permit-link"] [data-grant-revoke] [data-row-delete]'));

    expect(callTo('DELETE', '/permits/{userId}')).toBeUndefined();

    await click(q('[data-confirm-action]'));

    const sent = callTo('DELETE', '/permits/{userId}');

    expect(sent?.params).toMatchObject({
      path: { userId: 'u-vip' },
      query: { actionKeyOrRole: 'chat.permit-link' },
    });
  });
});

describe('Permissions layout', () => {
  it('shows one tab at a time, the team first, with counts that match the lists', async () => {
    await open();

    expect(texts('[role="tab"]')).toEqual([
      'Team 3',
      'Actions 5',
      'Per person 1',
    ]);

    expect(document.body.querySelector('[data-member="modmary"]')).not.toBeNull();
    expect(document.body.querySelector('[data-panel="action-matrix"]')).toBeNull();
    expect(document.body.querySelector('[data-panel="person-grants"]')).toBeNull();
  });

  it('opens a tab with its name in the address, so Back returns to the last one', async () => {
    await open();

    const tab = [...document.body.querySelectorAll('[role="tab"]')][2];

    tab?.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, button: 0 }));
    await settle();

    expect(router.currentRoute.value.query).toMatchObject({ view: 'capabilities' });

    expect(document.body.querySelector('[data-panel="person-grants"]')).not.toBeNull();
    expect(document.body.querySelector('[data-member="modmary"]')).toBeNull();
  });

  it('lists the actions by area in plain words, with how many each holds and how many changed', async () => {
    await open('actions');

    expect(texts('[data-area] [data-slot="summary-row-title"]')).toEqual(['Bot manager', 'Chat', 'OBS']);
    expect(q('[data-area="chat"]').textContent).toContain('3 actions');
    expect(q('[data-area="chat"]').textContent).toContain('1 changed');
    expect(q('[data-area="obs"]').textContent).not.toContain('changed');
    expect(q('[data-panel="action-areas"]').textContent).toContain('3 areas');
  });

  it('turns the order of the areas around with the sort button', async () => {
    await open('actions');
    await click(q('[data-list-sort-flip]'));

    expect(texts('[data-area] [data-slot="summary-row-title"]')).toEqual(['OBS', 'Chat', 'Bot manager']);

    await click(q('[data-list-sort-flip]'));

    expect(texts('[data-area] [data-slot="summary-row-title"]')).toEqual(['Bot manager', 'Chat', 'OBS']);
  });

  it('lines each Actions group label up with the panel title', async () => {
    await open('actions', 'bot');

    const labels = [...document.body.querySelectorAll<HTMLElement>('[data-panel="action-matrix"] h3')];

    expect(labels.length).toBeGreaterThan(0);

    for (const label of labels) {
      expect(label.classList.contains('px-2')).toBe(true);
    }
  });

  it('gives the area list the page, with no row marked, until an area is picked', async () => {
    await open('actions');

    expect(document.body.querySelector('[data-slot="list-detail-detail"]')).toBeNull();
    expect(document.body.querySelector('[data-area].bg-accent')).toBeNull();

    await click(q('[data-area="obs"]'));

    expect(document.body.querySelector('[data-slot="list-detail-detail"]')).not.toBeNull();
    expect(q('[data-area="obs"]').classList.contains('bg-accent')).toBe(true);
  });

  it('shows only the actions of the picked area and keeps the area in the address', async () => {
    await open('actions', 'bot');

    expect(document.body.querySelector('[data-action="bot:manager:author"]')).not.toBeNull();
    expect(document.body.querySelector('[data-action="chat.timeout"]')).toBeNull();

    await click(q('[data-area="obs"]'));

    expect(router.currentRoute.value.query).toMatchObject({ view: 'actions', area: 'obs' });
    expect(texts('[data-action] [data-slot="summary-row-title"]')).toEqual(['Switch scenes and sources in OBS']);
  });

  it('renders the picked area through the shared detail pane, with its Back link', async () => {
    const view = await open('actions', 'obs');
    const pane = view.findComponent(DetailEditorPane);

    expect(pane.exists()).toBe(true);
    expect(pane.props('open')).toBe(true);
    expect(pane.props('backLabel')).toBe('All areas');
    expect(pane.find('[data-detail-back]').text()).toBe('All areas');
    expect(pane.find('[data-action="bot:manager:author"]').exists()).toBe(false);
  });

  // Stoney 2026-11-03: "a close is a history pop". The real router on the real history.
  describe('history', () => {
    const page = '/app/settings/permissions';
    const backLink = (): HTMLElement => q('[data-detail-back]');

    beforeEach(() => {
      window.history.replaceState(null, '', '/');
    });

    it('opens an area with one step, switching areas adds none, and a close pops it', async () => {
      await open('actions', undefined, createWebHistory(), '/home');
      const start = position();

      await click(q('[data-area="obs"]'));
      expect(position()).toBe(start + 1);
      await click(q('[data-area="chat"]'));
      expect(position()).toBe(start + 1);
      expect(router.currentRoute.value.fullPath).toBe(`${page}?view=actions&area=chat`);

      await click(backLink());
      expect(position()).toBe(start);
      expect(router.currentRoute.value.fullPath).toBe(`${page}?view=actions`);

      await pressBack();
      expect(router.currentRoute.value.fullPath).toBe('/home');
    });

    it('closes a pasted link by replacing, so Back leaves the page', async () => {
      await open('actions', 'obs', createWebHistory(), '/home');
      const start = position();

      await click(backLink());
      expect(position()).toBe(start);
      expect(router.currentRoute.value.fullPath).toBe(`${page}?view=actions`);

      await pressBack();
      expect(router.currentRoute.value.fullPath).toBe('/home');
    });
  });

  it('names each action in plain words with what it allows below, never the key or the floor again', async () => {
    await open('actions', 'obs');

    const row = q('[data-action="obs:control"]');

    expect(row.querySelector('[data-slot="summary-row-title"]')?.textContent?.trim()).toBe(
      'Switch scenes and sources in OBS',
    );

    expect(row.textContent).toContain('Switch scenes, change sources and set the volume in OBS.');
    expect(row.textContent).not.toContain('obs:control');
    expect(row.textContent).not.toContain('Lowest allowed');
  });

  it('says what an action allows in Dutch to a Dutch viewer', async () => {
    i18n.global.mergeLocaleMessage('nl', nl);
    i18n.global.locale.value = 'nl';

    try {
      await open('actions', 'obs');

      expect(q('[data-action="obs:control"]').textContent).toContain(
        'In OBS van scène wisselen, bronnen aanpassen en het volume instellen.',
      );
    } finally {
      i18n.global.locale.value = 'en';
    }
  });

  it('says what a capability allows under the picker and on the grant', async () => {
    grants.push(capabilityGrant('g2', 'u-obs', 'obsolga', 'obs:control'));

    const wrapper = await open('capabilities');

    expect(q('[data-grant="u-obs:obs:control"]').textContent).toContain(
      'Switch scenes, change sources and set the volume in OBS.',
    );

    // A capability the dashboard has no sentence for shows its name once, not twice.
    expect(q('[data-grant="u-vip:chat.permit-link"]').textContent?.match(/Allow one link/g)).toHaveLength(1);

    selectLabeled(wrapper, 'Capability').vm.$emit('update:modelValue', 'chat.permit-link');
    await settle();

    expect(document.body.querySelector('[data-grant-hint]')).toBeNull();
  });

  // In the part of the row that drops under the text. Beside it, a phone showed the sentence one letter per line.
  it('keeps the level picker of an action out of the text column', async () => {
    await open('actions', 'obs');

    expect(
      q('[data-action="obs:control"] [data-slot="summary-row-trailing"] [data-action-level]'),
    ).not.toBeNull();
  });

  it('finds an action by a word from the sentence that says what it allows', async () => {
    await open('actions', 'obs');
    await type(q<HTMLInputElement>('[data-area-search] input'), 'volume');

    expect(texts('[data-area] [data-slot="summary-row-title"]')).toEqual(['OBS']);
  });

  it('names an action the dashboard does not know by the bot description, else by its area', async () => {
    await open('actions', 'chat');

    expect(texts('[data-action] [data-slot="summary-row-title"]')).toEqual([
      'Allow one link',
      'An action in Chat',
      'Time a viewer out',
    ]);
  });

  it('gives every action the server seeds an English and a Dutch name and sentence', () => {
    const root = process.cwd();
    const seeder = readFileSync(
      resolve(root, '../server/src/NomNomzBot.Infrastructure/Content/Identity/ActionDefinitionSeeder.cs'),
      'utf8',
    );
    const keys = [...seeder.matchAll(/^\s+[A-Za-z]+\(\s*"([a-z][a-z0-9_:.-]*)"/gm)].map((match) => match[1] ?? '');
    const named = (names: Record<string, string>): string[] =>
      keys.filter((key) => names[actionNameSlug(key)] === undefined);

    expect(keys.length).toBeGreaterThan(200);
    expect(named(en.dashboard.settings.permissions.action)).toEqual([]);
    expect(named(nl.dashboard.settings.permissions.action)).toEqual([]);
    expect(named(en.dashboard.settings.permissions.about)).toEqual([]);
    expect(named(nl.dashboard.settings.permissions.about)).toEqual([]);
  });

  it('finds an action by its key or description across every area', async () => {
    await open('actions', 'chat');
    await type(q<HTMLInputElement>('[data-area-search] input'), 'one link');

    expect(texts('[data-area] [data-slot="summary-row-title"]')).toEqual(['Chat']);
    expect(q('[data-area="chat"]').textContent).toContain('1 action');
    expect(texts('[data-action] [data-slot="summary-row-title"]')).toEqual(['Allow one link']);
  });

  it('finds an action by its plain name', async () => {
    await open('actions');
    await type(q<HTMLInputElement>('[data-area-search] input'), 'scenes');

    expect(texts('[data-area] [data-slot="summary-row-title"]')).toEqual(['OBS']);
  });
});

describe('Permissions route', () => {
  it('opens the real page from the sidebar entry, not a coming-soon scaffold', async () => {
    const entry = settingsNav
      .flatMap((group) => group.entries)
      .find((item) => item.route === 'dashboard-settings-permissions');
    const record = dashboardSettingsRoutes.find(
      (route) => route.name === 'dashboard-settings-permissions',
    );
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ ...record!, path: `/app/${record!.path}` }],
    });
    const loaded = await (record!.component as () => Promise<{ default: unknown }>)();

    expect(entry).toBeDefined();

    expect(router.resolve({ name: 'dashboard-settings-permissions' }).path).toBe(
      '/app/settings/permissions',
    );

    expect(record?.meta).toEqual({
      navMode: 'settings',
      action: 'roles:manage',
      titleKey: 'frame.nav.settingsPages.permissions',
    });

    expect(loaded.default).toBe(PermissionsView);
  });
});

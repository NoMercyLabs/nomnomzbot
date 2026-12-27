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
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils';
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createMemoryHistory, createRouter } from 'vue-router';

import { signInUrl } from '@/api/signIn';
import OwnPermissionDialog from '@/components/layout/OwnPermissionDialog.vue';
import { TooltipProvider } from '@/components/ui/tooltip';
import { askedPermission } from '@/composables/ownPermission';
import type * as HubModule from '@/realtime/dashboardHub';
import { i18n } from '@/i18n';
import appWords from '@/i18n/locales/en.json';
import { externalChatHandlers, type ExternalChatPayload } from '@/realtime/externalChat';

import ExternalChatView from '../ExternalChatView.vue';
import en from '../i18n/en.json';

const hub = vi.hoisted(() => ({
  startDashboardHub: vi.fn<typeof HubModule.startDashboardHub>(async () => undefined),
  joinTwitchChat: vi.fn<typeof HubModule.joinTwitchChat>(async (_id: string) => ({
    success: true,
    error: null,
    errorCode: null,
    missingScope: null,
  })),
  leaveTwitchChat: vi.fn<typeof HubModule.leaveTwitchChat>(async (_id: string) => undefined),
  sendTwitchChat: vi.fn<typeof HubModule.sendTwitchChat>(
    async (
      _id: string,
      _text: string,
      _replyTo: string | null,
    ): Promise<HubModule.ExternalChatSendAnswer> => ({
      success: true,
      error: null,
      errorCode: null,
      missingScope: null,
    }),
  ),
}));

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string, init: unknown) => Promise<Answer>>(
    async () => ({ error: {}, response: { ok: false, status: 404 } }),
  ),
  POST: vi.fn<(path: string, init: unknown) => Promise<Answer>>(
    async () => ({ error: {}, response: { ok: false, status: 404 } }),
  ),
  use: vi.fn<() => void>(),
}));

vi.mock('@/api/client', () => ({ client: http }));
vi.mock('@/realtime/dashboardHub', () => hub);

const broadcasterId = '4242';
const returnTo = `/me/otherstreamer/twitch?id=${broadcasterId}`;

const refusedSend = {
  success: false,
  error: 'Missing required scope \'user:write:chat\'.',
  errorCode: 'missing_scope',
  missingScope: 'user:write:chat',
} as const satisfies HubModule.ExternalChatSendAnswer;

function stubLeaving() {
  const assign = vi.fn<(url: string) => void>();

  vi.stubGlobal('location', { ...window.location, assign });

  return assign;
}

async function pressDialogAction(): Promise<void> {
  document.body.querySelector<HTMLElement>('[data-confirm-action]')?.click();
  await flushPromises();
}

const payload = (id: string, text: string): ExternalChatPayload => ({
  kind: 'Message',
  broadcasterTwitchId: broadcasterId,
  messageId: id,
  chatterTwitchId: '7',
  chatterLogin: 'someviewer',
  chatterDisplayName: 'SomeViewer',
  color: '#ff0000',
  text,
  fragments: [],
  badges: [],
  replyParentMessageId: null,
  timestamp: '2026-10-17T10:00:00Z',
});

function push(event: ExternalChatPayload): void {
  externalChatHandlers[0].handle({ queries: new QueryClient(), channelId: null }, event);
}

async function open() {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/me/:channel/twitch', component: ExternalChatView }],
  });

  await router.push(returnTo);
  await router.isReady();

  i18n.global.mergeLocaleMessage('en', appWords);
  i18n.global.mergeLocaleMessage('en', en);

  const wrapper = mount(
    {
      components: {
        ExternalChatView,
        OwnPermissionDialog,
        TooltipProvider,
      },
      // The dialog is mounted by App.vue; here it stands beside the view.
      template: '<TooltipProvider><ExternalChatView /><OwnPermissionDialog /></TooltipProvider>',
    },
    {
      attachTo: document.body,
      global: {
        plugins: [
          i18n,
          router,
          [VueQueryPlugin, { queryClient: new QueryClient() }],
          createPinia(),
        ],
      },
    },
  );

  await flushPromises();

  return wrapper;
}

// Each test starts on an empty page: a dialog left from the test before is not this test's dialog.
enableAutoUnmount(afterEach);

describe('ExternalChatView', () => {
  beforeEach(() => {
    setActivePinia(createPinia());
    vi.clearAllMocks();
    vi.unstubAllGlobals();
    sessionStorage.clear();
    askedPermission.value = null;

    vi.stubGlobal(
      'ResizeObserver',
      class {
        observe(): void {}
        unobserve(): void {}
        disconnect(): void {}
      },
    );

    vi.spyOn(HTMLElement.prototype, 'offsetHeight', 'get').mockReturnValue(40);
    vi.spyOn(HTMLElement.prototype, 'clientHeight', 'get').mockReturnValue(4000);
    vi.spyOn(HTMLElement.prototype, 'offsetWidth', 'get').mockReturnValue(600);
    HTMLElement.prototype.scrollTo = function (): void {} as typeof HTMLElement.prototype.scrollTo;

    hub.joinTwitchChat.mockResolvedValue({
      success: true,
      error: null,
      errorCode: null,
      missingScope: null,
    });

    hub.sendTwitchChat.mockResolvedValue({
      success: true,
      error: null,
      errorCode: null,
      missingScope: null,
    });
  });

  it('joins the channel by its Twitch id on mount', async () => {
    await open();

    expect(hub.joinTwitchChat).toHaveBeenCalledExactlyOnceWith(broadcasterId);
  });

  it('leaves the channel on unmount', async () => {
    const wrapper = await open();

    wrapper.unmount();

    expect(hub.leaveTwitchChat).toHaveBeenCalledExactlyOnceWith(broadcasterId);
  });

  it('renders a line the hub pushes and drops it when Twitch deletes it', async () => {
    const wrapper = await open();

    push(payload('m1', 'hello from another channel'));
    await flushPromises();

    expect(wrapper.text()).toContain('hello from another channel');
    expect(wrapper.text()).toContain('SomeViewer');

    push({ ...payload('m1', ''), kind: 'MessageDeleted' });
    await flushPromises();

    expect(wrapper.text()).not.toContain('hello from another channel');
  });

  it('ignores a line of another channel', async () => {
    const wrapper = await open();

    push({ ...payload('m2', 'wrong room'), broadcasterTwitchId: '999' });
    await flushPromises();

    expect(wrapper.text()).not.toContain('wrong room');
  });

  it('answers the message whose Reply is pressed, once', async () => {
    const wrapper = await open();

    push(payload('m1', 'who plays tonight?'));
    await flushPromises();
    await wrapper.find('[data-line-action="reply"]').trigger('click');
    await flushPromises();

    const box = wrapper.find('input[data-external-chat-input]');

    expect(wrapper.find('[data-reply-banner]').text()).toContain('who plays tonight?');
    expect(document.activeElement).toBe(box.element);

    await box.setValue('we do');
    await wrapper.find('form').trigger('submit');
    await flushPromises();

    expect(hub.sendTwitchChat).toHaveBeenCalledExactlyOnceWith(broadcasterId, 'we do', 'm1');
    expect(wrapper.find('[data-reply-banner]').exists()).toBe(false);
  });

  it('sends through the hub with the channel id and clears the box', async () => {
    const wrapper = await open();
    const box = wrapper.find('input[data-external-chat-input]');

    await box.setValue('hi there');
    await wrapper.find('form').trigger('submit');
    await flushPromises();

    expect(hub.sendTwitchChat).toHaveBeenCalledExactlyOnceWith(broadcasterId, 'hi there', null);
    expect((box.element as HTMLInputElement).value).toBe('');
  });

  it('keeps the typed line over the trip to Twitch and does not send it by itself', async () => {
    hub.sendTwitchChat.mockResolvedValue(refusedSend);
    const assign = stubLeaving();
    const wrapper = await open();

    await wrapper.find('input[data-external-chat-input]').setValue('hi');
    await wrapper.find('form').trigger('submit');
    await flushPromises();
    await pressDialogAction();

    expect(assign).toHaveBeenCalledExactlyOnceWith(signInUrl('twitch', returnTo, 'viewer'));

    wrapper.unmount();
    hub.sendTwitchChat.mockClear();

    const back = await open();
    const box = back.find('input[data-external-chat-input]');

    expect((box.element as HTMLInputElement).value).toBe('hi');
    expect(hub.sendTwitchChat).not.toHaveBeenCalled();
  });

  it('never asks a person who has the permission', async () => {
    const wrapper = await open();

    await wrapper.find('input[data-external-chat-input]').setValue('hi');
    await wrapper.find('form').trigger('submit');
    await flushPromises();

    expect(document.body.querySelector('[data-confirm-action]')).toBeNull();
    expect(wrapper.find('[data-own-permission]').exists()).toBe(false);
  });

  it('opens quietly when the chat cannot be read, and asks only on the button', async () => {
    hub.joinTwitchChat.mockResolvedValue({
      success: false,
      error: 'Missing required scope.',
      errorCode: 'missing_scope',
      missingScope: 'user:read:chat',
    });

    const assign = stubLeaving();
    const wrapper = await open();

    expect(document.body.querySelector('[data-confirm-action]')).toBeNull();

    await wrapper.find('[data-give-permission]').trigger('click');
    await flushPromises();
    await pressDialogAction();

    expect(assign).toHaveBeenCalledExactlyOnceWith(signInUrl('twitch', returnTo, 'viewer'));
  });

  it('says once that the chat did not open, and Try again joins it', async () => {
    hub.joinTwitchChat.mockResolvedValueOnce({
      success: false,
      error: 'The chat link is not up yet.',
      errorCode: null,
      missingScope: null,
    });

    const wrapper = await open();

    expect(wrapper.findAll('[role="alert"]')).toHaveLength(1);
    expect(wrapper.text()).not.toContain(en.dashboard.chat.external.empty);

    await wrapper.find('[data-slot="panel-error"] button').trigger('click');
    await flushPromises();

    expect(hub.joinTwitchChat).toHaveBeenCalledTimes(2);
    expect(wrapper.find('[role="alert"]').exists()).toBe(false);
    expect(wrapper.text()).toContain(en.dashboard.chat.external.empty);
  });

  it('shows no moderation controls', async () => {
    const wrapper = await open();

    push(payload('m3', 'viewer only'));
    await flushPromises();

    expect(wrapper.find('[data-mod-tools-toggle]').exists()).toBe(false);
    expect(wrapper.find('[data-chat-ban]').exists()).toBe(false);
  });
});

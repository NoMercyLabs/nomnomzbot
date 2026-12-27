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

import { flushPromises, mount } from '@vue/test-utils';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { restoredChannel } from '@/composables/restoredChannel';
import { i18n } from '@/i18n';
import { adminHubStatus, dashboardHubStatus } from '@/realtime/hubStatus';
import { closedReason } from '@/router/closedAddress';

import FrameNotice from '../FrameNotice.vue';

const endsAt = '2027-01-15T12:00:00Z';
const lostPin = ref(false);
const dismissLostPin = vi.fn<() => void>(() => {
  lostPin.value = false;
});

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ lostPin, dismissLostPin }),
}));

const signOut = vi.fn<() => Promise<void>>(async () => undefined);
const push = vi.fn<(to: object) => Promise<void>>(async () => undefined);

vi.mock('@/api/auth', async (importOriginal) => ({
  ...await importOriginal<typeof import('@/api/auth')>(),
  signOut: () => signOut(),
}));

vi.mock('vue-router', async (importOriginal) => ({
  ...await importOriginal<typeof import('vue-router')>(),
  useRoute: () => ({ fullPath: '/app/admin/tenants?page=2' }),
  useRouter: () => ({ push }),
}));

function mountNotice() {
  return mount(FrameNotice, { global: { plugins: [i18n] } });
}

beforeEach(() => {
  dashboardHubStatus.value = 'offline';
  adminHubStatus.value = 'offline';
  lostPin.value = false;
  closedReason.value = null;
  restoredChannel.value = null;
});

describe('the notice of the frame', () => {
  it('shows nothing while nothing was refused or lost', () => {
    expect(mountNotice().find('[data-slot="frame-notice"]').exists()).toBe(false);
  });

  it.each([dashboardHubStatus, adminHubStatus])(
    'says the page is not live when the bot refused a live link',
    (status) => {
      status.value = 'refused';

      expect(mountNotice().get('[data-slot="frame-not-live"] p').text()).toBe(
        'This page no longer updates by itself, because the bot refused your sign-in. ' +
        'Sign in again to see changes as they happen.',
      );
    },
  );

  it('signs in again and comes back to the same page', async () => {
    adminHubStatus.value = 'refused';

    await mountNotice().get('[data-slot="frame-sign-in-again"]').trigger('click');
    await flushPromises();

    expect(signOut).toHaveBeenCalledOnce();

    expect(push).toHaveBeenCalledWith({
      name: 'login',
      query: { return_to: '/app/admin/tenants?page=2' },
    });
  });

  it('says nothing about live updates while the link only reconnects', () => {
    dashboardHubStatus.value = 'reconnecting';

    expect(mountNotice().find('[data-slot="frame-not-live"]').exists()).toBe(false);
  });

  it('explains a saved channel that is gone, and Dismiss clears it', async () => {
    lostPin.value = true;
    const notice = mountNotice();

    expect(notice.text()).toContain('The channel you had open is no longer available.');

    await notice.get('[data-slot="frame-notice-dismiss"]').trigger('click');

    expect(dismissLostPin).toHaveBeenCalledTimes(1);
    expect(notice.find('[data-slot="frame-notice"]').exists()).toBe(false);
  });

  it('explains a billing address closed on a self-hosted bot, and Dismiss clears the reason', async () => {
    closedReason.value = 'hosted';
    const notice = mountNotice();

    expect(notice.text()).toContain('hosted');

    await notice.get('[data-slot="frame-notice-dismiss"]').trigger('click');

    expect(closedReason.value).toBeNull();
  });

  it('names the accounts to connect again after a restore, until Dismiss', async () => {
    restoredChannel.value = { accountsToReconnect: ['twitch', 'own_bot', 'streamelements'] };
    const notice = mountNotice();

    await vi.waitFor(() => {
      expect(notice.text()).toContain('StreamElements');
    }, { timeout: 4000 });

    expect(notice.text()).toContain('Twitch');
    expect(notice.text()).toContain('your own bot account');
    expect(notice.find('[data-paid-plan]').exists()).toBe(false);

    await notice.get('[data-slot="frame-notice-dismiss"]').trigger('click');

    expect(restoredChannel.value).toBeNull();
    expect(notice.find('[data-slot="frame-notice"]').exists()).toBe(false);
  });

  it.each([
    [
      'ends on a known day',
      {
        name: 'Pro',
        state: 'ending',
        endsAt,
      },
      'The Pro plan ends on Jan\u00A015,\u00A02027. ' +
      'To keep it, open Billing for that channel and choose Keep my plan.',
    ],
    [
      'ends on a day that is not known',
      { name: 'Pro', state: 'ending' },
      'The Pro plan ends when the paid period is over. ' +
      'To keep it, open Billing for that channel and choose Keep my plan.',
    ],
    [
      'is over',
      {
        name: 'Pro',
        state: 'ended',
        endsAt,
      },
      'The Pro plan is over. To have a plan again, choose one in Billing.',
    ],
    [
      'still runs until a known day',
      {
        name: 'Pro',
        state: 'running',
        endsAt,
      },
      'The Pro plan still runs and renews on Jan\u00A015,\u00A02027.',
    ],
    [
      'still runs until a day that is not known',
      { name: 'Pro', state: 'running' },
      'The Pro plan still runs and renews when the paid period is over.',
    ],
  ])('says after a restore that the paid plan %s, until Dismiss', async (_, paidPlan, words) => {
    restoredChannel.value = { accountsToReconnect: [], paidPlan };
    const notice = mountNotice();

    expect(notice.text()).toContain('Your channel is back.');
    expect(notice.get('[data-paid-plan]').text()).toBe(words);

    await notice.get('[data-slot="frame-notice-dismiss"]').trigger('click');

    expect(restoredChannel.value).toBeNull();
    expect(notice.find('[data-slot="frame-notice"]').exists()).toBe(false);
  });

  it('names the accounts and the plan in one notice', async () => {
    restoredChannel.value = {
      accountsToReconnect: ['twitch'],
      paidPlan: { name: 'Pro', state: 'ended' },
    };

    const notice = mountNotice();

    await vi.waitFor(() => {
      expect(notice.text()).toContain('Connect these accounts again: Twitch.');
    }, { timeout: 4000 });

    expect(notice.text()).toContain('The Pro plan is over.');
  });

  it('shows nothing after a restore that lost nothing', () => {
    restoredChannel.value = { accountsToReconnect: [] };

    expect(mountNotice().find('[data-slot="frame-notice"]').exists()).toBe(false);
  });

  it('explains why the viewer chat opened the full chat', () => {
    closedReason.value = 'viewerChat';

    expect(mountNotice().text()).toContain('full chat');
  });
});

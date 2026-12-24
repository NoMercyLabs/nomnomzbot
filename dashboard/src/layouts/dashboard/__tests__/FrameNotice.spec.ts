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

import { mount } from '@vue/test-utils';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { accountsToReconnect } from '@/composables/accountsToReconnect';
import { i18n } from '@/i18n';
import { closedReason } from '@/router/closedAddress';

import FrameNotice from '../FrameNotice.vue';

const lostPin = ref(false);
const dismissLostPin = vi.fn<() => void>(() => {
  lostPin.value = false;
});

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ lostPin, dismissLostPin }),
}));

function mountNotice() {
  return mount(FrameNotice, { global: { plugins: [i18n] } });
}

beforeEach(() => {
  lostPin.value = false;
  closedReason.value = null;
  accountsToReconnect.value = [];
});

describe('the notice of the frame', () => {
  it('shows nothing while nothing was refused or lost', () => {
    expect(mountNotice().find('[data-slot="frame-notice"]').exists()).toBe(false);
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
    accountsToReconnect.value = ['twitch', 'own_bot', 'streamelements'];
    const notice = mountNotice();

    await vi.waitFor(() => {
      expect(notice.text()).toContain('StreamElements');
    }, { timeout: 4000 });

    expect(notice.text()).toContain('Twitch');
    expect(notice.text()).toContain('your own bot account');

    await notice.get('[data-slot="frame-notice-dismiss"]').trigger('click');

    expect(accountsToReconnect.value).toEqual([]);
    expect(notice.find('[data-slot="frame-notice"]').exists()).toBe(false);
  });

  it('explains why the viewer chat opened the full chat', () => {
    closedReason.value = 'viewerChat';

    expect(mountNotice().text()).toContain('full chat');
  });
});

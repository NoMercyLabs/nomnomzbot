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
import { afterEach, describe, expect, it, vi } from 'vitest';
import { computed, defineComponent, h, ref } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { setWidth } from '@/__tests__/viewport';
import { i18n } from '@/i18n';
import DashboardLayout from '@/layouts/DashboardLayout.vue';
import ProfileMenu from '@/layouts/dashboard/ProfileMenu.vue';

const user = ref<{
  displayName: string;
  profileImageUrl: string | null;
  isAdmin: boolean;
}>({
  displayName: 'Streamer',
  profileImageUrl: null,
  isAdmin: false,
});

vi.mock('@/api/auth', () => ({
  useCurrentUser: () => ({ data: user }),
  signOut: vi.fn<() => Promise<void>>(),
  // Signed out for the live hubs: these tests cover the frame, not live updates.
  useSignedIn: () => ref(false),
  getAccessToken: () => '',
  // Not acting as anyone: the act-as Exit stays out of the frame.
  useActingAs: () => ref(false),
  useIdentityChanges: () => ref(0),
  acceptAccessToken: vi.fn<(token: string) => void>(),
  exitActAs: vi.fn<() => Promise<void>>(),
  isSignedIn: () => true,
}));

type Suspension = {
  status: string;
  reason: string | null;
  suspendedAt: string | null;
  contactUrl: string | null;
};

const current = ref<{
  chatColor: string | null;
  displayName?: string;
  suspension?: Suspension | null;
} | null>(null);

// Each test that changes the channel brings its own ref, so a frame left mounted by another test stays still.
const channelSource = { channelId: ref<string | null>(null) };

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channels: ref([]),
    current,
    channelId: channelSource.channelId,
    isPending: ref(false),
    isLoaded: ref(true),
    lostPin: ref(false),
    dismissLostPin: vi.fn<() => void>(),
    choose: vi.fn<() => Promise<void>>(),
  }),
}));

// What the bot says the person may do; null means it has not answered yet.
const heldKeys = ref<string[] | null>(null);

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: computed(() => heldKeys.value !== null),
    held: computed(() => new Set<string>(heldKeys.value ?? [])),
    can: (key: string) => heldKeys.value?.includes(key) === true,
  }),
}));

// The intent prefetch has its own spec; these tests cover the frame, which has no query client here.
vi.mock('@/composables/useIntentPrefetch', () => ({ useIntentPrefetch: () => undefined }));
vi.mock('../useReadableRedirect', () => ({ useReadableRedirect: () => undefined }));
// The guide that opens by itself has its own spec, and reads the bot.
vi.mock('../useBotGuideOpener', () => ({ useBotGuideOpener: () => undefined }));
// The invite message after a sign-in has its own spec; these tests cover the frame.
vi.mock('@/composables/useInviteOutcome', () => ({ useInviteOutcome: () => undefined }));

const offerOpen = ref(false);
const nothingToRestore = ref(false);

vi.mock('@/composables/useRestoreOffer', () => ({
  useRestoreOffer: () => ({
    rows: ref([]),
    isFailed: ref(false),
    isOpen: offerOpen,
    isNothingLeft: nothingToRestore,
    isBusy: ref(false),
    error: ref(undefined),
    retry: () => undefined,
    restore: () => undefined,
  }),
}));

const stub = (slot: string) => defineComponent({ render: () => h('div', { 'data-stub': slot }) });

function mountLayout(width: number): VueWrapper {
  setWidth(width);

  const framed: Router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/commands',
        component: stub('page'),
        meta: { action: 'commands:read' },
      },
      { path: '/app/u/:channelName/:rest*', component: stub('page') },
      { path: '/app/:rest(.*)*', component: stub('page') },
    ],
  });

  return mount(DashboardLayout, {
    global: {
      plugins: [i18n, framed],
      stubs: {
        DashboardSidebar: stub('sidebar'),
        NavRail: stub('rail'),
        BottomBar: stub('bottom'),
        PageNoAccess: stub('no-access'),
        ChannelSwitch: stub('switch'),
        ShieldToggle: stub('shield'),
        ErrorInbox: stub('inbox'),
        ProfileMenu: stub('profile'),
        ProfileDialog: stub('profile-dialog'),
        RouterView: stub('view'),
      },
    },
  });
}

function frames(wrapper: VueWrapper): string[] {
  return wrapper.findAll('[data-stub]').map((node) => node.attributes('data-stub') as string);
}

afterEach(() => {
  document.body.innerHTML = '';

  user.value = {
    displayName: 'Streamer',
    profileImageUrl: null,
    isAdmin: false,
  };

  current.value = null;
  channelSource.channelId = ref(null);
  offerOpen.value = false;
  nothingToRestore.value = false;
  heldKeys.value = null;
  document.documentElement.removeAttribute('style');
});

describe('the theme of the frame', () => {
  it('paints the accent in the color of the chosen channel, and follows a switch', async () => {
    current.value = { chatColor: '#E05A00' };
    mountLayout(1100);
    await flushPromises();

    expect(document.documentElement.style.getPropertyValue('--primary')).toBe('rgb(224 90 0)');

    current.value = { chatColor: '#00AA55' };
    await flushPromises();

    expect(document.documentElement.style.getPropertyValue('--primary')).not.toBe('rgb(224 90 0)');

    // The focus line keeps its own color: a red channel color would make it look like the edge of a wrong field.
    expect(document.documentElement.style.getPropertyValue('--ring')).toBe('');
  });

  it('keeps the approved pink for a channel without a color', async () => {
    current.value = { chatColor: null };
    mountLayout(1100);
    await flushPromises();

    expect(document.documentElement.style.getPropertyValue('--primary')).toBe('rgb(255 1 79)');
  });
});

describe('a change of channel', () => {
  // A page keeps what was typed. If the same page instance served channel B, a draft typed for A could be saved to B.
  it('gives the page a fresh start, so a draft typed for one channel is gone on the next', async () => {
    let starts = 0;

    const page = defineComponent({
      setup() {
        starts += 1;

        return () => h('div', { 'data-stub': 'view' });
      },
    });

    const channelId = ref<string | null>('channel-a');

    channelSource.channelId = channelId;
    setWidth(1100);

    const framed = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/app/:rest(.*)*', component: page }],
    });

    await framed.push('/app/stream');
    await framed.isReady();

    mount(DashboardLayout, {
      global: {
        plugins: [i18n, framed],
        stubs: {
          DashboardSidebar: stub('sidebar'),
          NavRail: stub('rail'),
          BottomBar: stub('bottom'),
          ChannelSwitch: stub('switch'),
          ShieldToggle: stub('shield'),
          ErrorInbox: stub('inbox'),
          ProfileMenu: stub('profile'),
          ProfileDialog: stub('profile-dialog'),
        },
      },
    });

    await flushPromises();
    channelId.value = 'channel-b';
    await flushPromises();

    expect(starts).toBe(2);
  });
});

describe('the dashboard frame by window width', () => {
  // Stoney, 2026-12-09: "A mobile menu should not squeeze the page". The full sidebar left a list page about 580px.
  it('shows the icon rail, not the sidebar, in a 1000px window so the page keeps its width', () => {
    const shown = frames(mountLayout(1000));

    expect(shown).toContain('rail');
    expect(shown).not.toContain('sidebar');
  });

  it('shows the sidebar from 1024 px and no rail or bottom bar', () => {
    const shown = frames(mountLayout(1100));

    expect(shown).toContain('sidebar');
    expect(shown).not.toContain('rail');
    expect(shown).not.toContain('bottom');
  });

  it('puts no bar above the page on a wide screen, so the page header is the only header', () => {
    const wrapper = mountLayout(1100);

    expect(wrapper.find('[data-slot="frame-header"]').exists()).toBe(false);
    expect(frames(wrapper)).not.toContain('shield');
  });

  it('shows the icon rail between 600 and 1023 px', () => {
    const shown = frames(mountLayout(700));

    expect(shown).toContain('rail');
    expect(shown).not.toContain('sidebar');
    expect(shown).not.toContain('bottom');
  });

  it('offers one action footer slot directly above the bottom bar on a phone', () => {
    const wrapper = mountLayout(390);
    const slots = wrapper.findAll('[data-slot=frame-action-footer]');

    expect(slots).toHaveLength(1);
    expect(slots[0]?.element.nextElementSibling?.getAttribute('data-stub')).toBe('bottom');
  });

  it('shows the bottom bar under 600 px, with the channel switch in the header', () => {
    const shown = frames(mountLayout(400));

    expect(shown).toContain('bottom');
    expect(shown).toContain('switch');
    expect(shown).not.toContain('sidebar');
    expect(shown).not.toContain('rail');
  });
});

describe('the offer to bring a deleted channel back', () => {
  it('is the page while the person has no channel at all', () => {
    offerOpen.value = true;
    const wrapper = mountLayout(1100);

    expect(wrapper.find('[data-slot="deleted-channel-offer"]').exists()).toBe(true);
    expect(frames(wrapper)).not.toContain('view');
  });

  it('leaves the page of a moderated channel open', () => {
    offerOpen.value = true;
    channelSource.channelId = ref('channel-a');
    const wrapper = mountLayout(1100);

    expect(wrapper.find('[data-slot="deleted-channel-offer"]').exists()).toBe(false);
    expect(frames(wrapper)).toContain('view');
  });
});

describe('a person with no channel and none to bring back', () => {
  it('reads that the time to bring a deleted channel back is over, not an empty page', () => {
    nothingToRestore.value = true;
    const wrapper = mountLayout(1100);
    const state = wrapper.get('[data-slot="no-channel"]');

    expect(state.text()).toContain('the time to bring it back is over');
    expect(state.get('a').attributes('href')).toBe('/me');
    expect(frames(wrapper)).not.toContain('view');
  });

  it('keeps the page of a moderated channel', () => {
    nothingToRestore.value = true;
    channelSource.channelId = ref('channel-a');
    const wrapper = mountLayout(1100);

    expect(wrapper.find('[data-slot="no-channel"]').exists()).toBe(false);
    expect(frames(wrapper)).toContain('view');
  });
});

describe('a page the person does not hold the read key of', () => {
  it('is explained in place beside the sidebar, and opens once the key is given', async () => {
    channelSource.channelId = ref('channel-a');
    heldKeys.value = ['dashboard:read'];
    const wrapper = mountLayout(1100);

    await wrapper.vm.$router.push('/app/commands');
    await flushPromises();

    expect(frames(wrapper)).toEqual(expect.arrayContaining(['sidebar', 'no-access']));
    expect(frames(wrapper)).not.toContain('view');

    heldKeys.value = ['dashboard:read', 'commands:read'];
    await flushPromises();

    expect(frames(wrapper)).toContain('view');
    expect(frames(wrapper)).not.toContain('no-access');
  });
});

describe('a link to a channel the person cannot manage', () => {
  it('shows the no-access state instead of the page', async () => {
    const wrapper = mountLayout(1100);

    await wrapper.vm.$router.push('/app/u/stranger/stream');
    await flushPromises();

    const state = wrapper.find('[data-slot="channel-no-access"]');

    expect(state.exists()).toBe(true);
    expect(state.text()).toContain('stranger');
    expect(frames(wrapper)).not.toContain('view');
  });

  it.each([
    [null, '/me', 'Go to My channels'],
    [{ chatColor: null }, '/app', 'Go to my dashboard'],
  ])('offers one way forward with the own channel %o', async (own, href, label) => {
    current.value = own;
    const wrapper = mountLayout(1100);

    await wrapper.vm.$router.push('/app/u/stranger/stream');
    await flushPromises();

    const ways = wrapper.get('[data-slot="channel-no-access"]').findAll('a, button');

    expect(ways.map((way) => [way.attributes('href'), way.text()])).toEqual([[href, label]]);
  });

  it('shows the page on the short route', async () => {
    const wrapper = mountLayout(1100);

    await flushPromises();

    expect(wrapper.find('[data-slot="channel-no-access"]').exists()).toBe(false);
    expect(frames(wrapper)).toContain('view');
  });
});

describe('a channel the platform suspended', () => {
  const suspended = {
    status: 'suspended',
    reason: 'Spam reports',
    suspendedAt: '2026-10-18T10:00:00Z',
    contactUrl: 'https://support.example.org/contact',
  } as const satisfies Suspension;

  it('shows the suspended view with the reason and the contact link on load, and no navigation', async () => {
    current.value = {
      chatColor: null,
      displayName: 'Streamer',
      suspension: suspended,
    };

    const wrapper = mountLayout(1100);

    await flushPromises();

    const state = wrapper.find('[data-slot="channel-suspended"]');

    expect(state.exists()).toBe(true);
    expect(state.text()).toContain('Streamer');
    expect(wrapper.find('[data-slot="suspension-reason"]').text()).toBe('Spam reports');
    expect(wrapper.find('[data-slot="suspension-contact"]').attributes('href')).toBe(suspended.contactUrl);
    expect(frames(wrapper)).not.toContain('view');
    expect(frames(wrapper)).not.toContain('sidebar');
  });

  it('enters the suspended view live when the channel row turns suspended', async () => {
    current.value = {
      chatColor: null,
      displayName: 'Streamer',
      suspension: null,
    };

    const wrapper = mountLayout(1100);

    await flushPromises();

    expect(frames(wrapper)).toContain('view');

    current.value = {
      chatColor: null,
      displayName: 'Streamer',
      suspension: suspended,
    };

    await flushPromises();

    expect(wrapper.find('[data-slot="channel-suspended"]').exists()).toBe(true);
    expect(frames(wrapper)).not.toContain('view');
  });

  it('leaves the suspended view live when the channel is reinstated', async () => {
    current.value = {
      chatColor: null,
      displayName: 'Streamer',
      suspension: suspended,
    };

    const wrapper = mountLayout(1100);

    await flushPromises();

    current.value = {
      chatColor: null,
      displayName: 'Streamer',
      suspension: null,
    };

    await flushPromises();

    expect(wrapper.find('[data-slot="channel-suspended"]').exists()).toBe(false);
    expect(frames(wrapper)).toContain('view');
    expect(frames(wrapper)).toContain('sidebar');
  });

  it('says who to ask instead of linking when no support contact is set', async () => {
    current.value = {
      chatColor: null,
      displayName: 'Streamer',
      suspension: {
        ...suspended,
        contactUrl: null,
      },
    };

    const wrapper = mountLayout(1100);

    await flushPromises();

    expect(wrapper.find('[data-slot="suspension-contact"]').exists()).toBe(false);
    expect(wrapper.find('[data-slot="suspension-no-contact"]').exists()).toBe(true);
  });
});

describe('the profile menu', () => {
  const page = defineComponent({ render: () => h('div') });

  async function openMenu(isAdmin: boolean): Promise<string> {
    user.value = {
      displayName: 'Streamer',
      profileImageUrl: null,
      isAdmin,
    };

    setWidth(1000);
    const router: Router = createRouter({
      history: createMemoryHistory(),
      routes: [
        {
          name: 'dashboard-admin-tenants',
          path: '/admin',
          component: page,
        },
        {
          name: 'dashboard-settings',
          path: '/settings',
          component: page,
        },
      ],
    });
    const wrapper: VueWrapper = mount(ProfileMenu, {
      attachTo: document.body,
      global: { plugins: [i18n, router] },
    });

    await wrapper.find('[data-slot="profile-menu"]').trigger('click');
    await flushPromises();

    return document.body.textContent ?? '';
  }

  it('offers Platform admin to an admin', async () => {
    expect(await openMenu(true)).toContain('Platform admin');
  });

  it('does not offer Platform admin to anyone else', async () => {
    const text = await openMenu(false);

    expect(text).toContain('Sign out');
    expect(text).not.toContain('Platform admin');
  });
});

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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent, h, ref } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { shortcutListOpen } from '@/composables/useShortcut';
import { i18n } from '@/i18n';

import ProfileMenu from '../ProfileMenu.vue';

const user = ref({
  displayName: 'Streamer',
  profileImageUrl: null,
  isAdmin: false,
});

vi.mock('@/api/auth', () => ({
  useCurrentUser: () => ({ data: user }),
  signOut: vi.fn<() => Promise<void>>(async () => undefined),
}));

// The menu of the owner of the channel: the only one that can preview a smaller role.
vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ current: ref({ kind: 'own' }) }),
}));

// Stoney 2026-10-20 ("need i say more about this?"): the account menu is a real menu like the sidebar user menu of
// shadcn: a label with the name, plain items, a Language submenu and no underlined links.
const page = defineComponent({ render: () => h('div') });
let wrapper: VueWrapper | null = null;

// jsdom has no Fullscreen API. VueUse needs a request method, an exit method and a fullscreen state flag to call the
// browser "supported", so this stands in for Chrome: entering sets the element, exiting clears it, both fire the event.
let fullscreenElement: Element | null = null;

function changeFullscreenElement(next: Element | null): void {
  fullscreenElement = next;
  document.dispatchEvent(new Event('fullscreenchange'));
}

function installFullscreenApi(): void {
  fullscreenElement = null;

  Object.defineProperty(document, 'fullscreenElement', { get: () => fullscreenElement, configurable: true });
  Object.defineProperty(document, 'webkitIsFullScreen', { get: () => fullscreenElement !== null, configurable: true });

  Object.defineProperty(document, 'exitFullscreen', {
    value: vi.fn<() => Promise<void>>(async () => changeFullscreenElement(null)),
    configurable: true,
  });

  const root = document.documentElement;

  Object.defineProperty(root, 'requestFullscreen', {
    value: vi.fn<() => Promise<void>>(async () => changeFullscreenElement(root)),
    configurable: true,
  });
}

function removeFullscreenApi(): void {
  Reflect.deleteProperty(document, 'fullscreenElement');
  Reflect.deleteProperty(document, 'webkitIsFullScreen');
  Reflect.deleteProperty(document, 'exitFullscreen');
  Reflect.deleteProperty(document.documentElement, 'requestFullscreen');
}

async function mountMenu(path: string): Promise<void> {
  const router: Router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        name: 'dashboard-settings',
        path: '/settings',
        component: page,
      },
      {
        name: 'dashboard-admin-tenants',
        path: '/admin/tenants',
        component: page,
      },
      {
        name: 'u:dashboard-commands',
        path: '/u/:channelName/commands',
        component: page,
      },
      {
        name: 'login',
        path: '/login',
        component: page,
      },
      {
        path: '/me',
        component: page,
      },
    ],
  });

  await router.push(path);

  wrapper = mount(ProfileMenu, {
    attachTo: document.body,
    global: { plugins: [i18n, router] },
  });
}

async function clickTrigger(): Promise<void> {
  await wrapper!.get('[data-slot="profile-menu"]').trigger('click');
  await flushPromises();
}

async function openMenu(path = '/settings'): Promise<void> {
  await mountMenu(path);
  await clickTrigger();
}

function link(label: string): HTMLAnchorElement | undefined {
  return [...document.body.querySelectorAll<HTMLAnchorElement>('[role="menu"] a')].find(
    (anchor) => anchor.textContent?.trim() === label,
  );
}

function items(): string[] {
  const nodes = document.body.querySelectorAll('[role="menuitem"], [role="menuitemradio"]');

  return [...nodes].map((node) => node.textContent?.trim() ?? '');
}

function fullscreenEntry(): HTMLElement | null {
  return document.body.querySelector<HTMLElement>('[data-slot="fullscreen-toggle"]');
}

beforeEach(installFullscreenApi);

afterEach(() => {
  wrapper?.unmount();
  wrapper = null;
  document.body.innerHTML = '';

  user.value = {
    displayName: 'Streamer',
    profileImageUrl: null,
    isAdmin: false,
  };

  removeFullscreenApi();
});

describe('the account menu', () => {
  it('is a menu: the name as its label, then the entries in order with Sign out last', async () => {
    await openMenu();

    expect(document.body.querySelector('[role="menu"]')).not.toBeNull();
    expect(document.body.querySelector('[data-slot="dropdown-menu-label"]')?.textContent).toBe('Streamer');

    expect(items()).toEqual([
      'Readability',
      'Help with this page',
      'Keyboard shortcuts',
      'Viewer pages',
      'View as moderator',
      'View as viewer',
      'Language',
      'Fullscreen',
      'Sign out',
    ]);
  });

  it('opens the list of keyboard shortcuts from its entry', async () => {
    shortcutListOpen.value = false;
    await openMenu();

    document.body.querySelector<HTMLElement>('[data-slot="shortcuts-entry"]')!.click();
    await flushPromises();

    expect(shortcutListOpen.value).toBe(true);
    shortcutListOpen.value = false;
  });

  // A voice user says what they see, so the spoken name may not replace the visible one.
  it('speaks the visible name and role before what the button is for', async () => {
    await mountMenu('/settings');

    const trigger = wrapper!.get('[data-slot="profile-menu"]');

    expect(trigger.attributes('aria-label')).toBeUndefined();
    expect(trigger.text()).toMatch(/Streamer.*Broadcaster.*Account menu/s);
    expect(trigger.get('[data-slot="avatar"]').attributes('aria-hidden')).toBe('true');
  });

  // styles/frame.css underlines every `a:not([data-slot])`. jsdom loads no stylesheet, so the test checks the selector
  // itself: a link entry keeps its menu-item slot, and the underline rule skips it.
  it('keeps the slot on every link entry, so the page link underline skips it', async () => {
    user.value = {
      displayName: 'Streamer',
      profileImageUrl: null,
      isAdmin: true,
    };

    await openMenu();

    const links = [...document.body.querySelectorAll('[role="menu"] a')];

    expect(links.map((link) => link.textContent?.trim())).toEqual([
      'Readability',
      'Help with this page',
      'Viewer pages',
      'Platform admin',
    ]);

    expect(document.body.querySelectorAll('[role="menu"] a:not([data-slot])')).toHaveLength(0);
  });

  it('asks the page to go fullscreen, offers to leave once it did, and leaves on the second pick', async () => {
    await openMenu();

    expect(fullscreenEntry()?.textContent?.trim()).toBe('Fullscreen');

    fullscreenEntry()!.click();
    await flushPromises();

    expect(document.documentElement.requestFullscreen).toHaveBeenCalledTimes(1);
    expect(fullscreenElement).toBe(document.documentElement);

    await clickTrigger();

    expect(fullscreenEntry()?.textContent?.trim()).toBe('Exit fullscreen');

    fullscreenEntry()!.click();
    await flushPromises();

    expect(document.exitFullscreen).toHaveBeenCalledTimes(1);
    expect(fullscreenElement).toBeNull();
  });

  it('offers no fullscreen entry where the browser has no Fullscreen API', async () => {
    removeFullscreenApi();
    await openMenu();

    expect(fullscreenEntry()).toBeNull();

    expect(items()).toEqual([
      'Readability',
      'Help with this page',
      'Keyboard shortcuts',
      'Viewer pages',
      'View as moderator',
      'View as viewer',
      'Language',
      'Sign out',
    ]);
  });

  // Stoney 2026-10-29: "i also need to be able to enter a normal user view without a magic button within the streamer
  // or mod dashboard view". The viewer pages are a plain link of the menu; the preview entries swap the identity.
  it('opens the viewer pages with a plain link', async () => {
    await openMenu();

    expect(link('Viewer pages')?.getAttribute('href')).toBe('/me');
  });

  it.each([
    ['/settings', 'https://docs.nomnomz.bot/reference/settings/readability'],
    ['/u/streamer/commands', 'https://docs.nomnomz.bot/reference/commands/create-a-command'],
    ['/admin/tenants', 'https://docs.nomnomz.bot/reference/self-hosting/admin-console'],
    ['/me', 'https://docs.nomnomz.bot'],
  ])('opens the docs page of the screen %s in a new tab', async (path, address) => {
    await openMenu(path);

    const help = link('Help with this page');

    expect(help?.getAttribute('href')).toBe(address);
    expect(help?.getAttribute('target')).toBe('_blank');
    expect(help?.getAttribute('rel')).toContain('noopener');
  });
});

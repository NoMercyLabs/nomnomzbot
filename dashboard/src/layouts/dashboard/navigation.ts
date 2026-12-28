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

import type { Component } from 'vue';
import ArrowLeft from '~icons/nnz/arrow-left';
import BarChart from '~icons/nnz/bar-chart';
import ChartLine from '~icons/nnz/chart-positive';
import ChatBubble from '~icons/nnz/chat-bubble';
import ChatMessages from '~icons/nnz/chat-messages';
import Code from '~icons/nnz/code';
import Coins from '~icons/nnz/coins';
import Dices from '~icons/nnz/dices';
import Gem from '~icons/nnz/gem';
import Gift from '~icons/nnz/gift-card';
import Grid from '~icons/nnz/grid';
import Handshake from '~icons/nnz/handshake';
import Home from '~icons/nnz/home';
import Layers from '~icons/nnz/layers';
import Locked from '~icons/nnz/locked';
import LiveStream from '~icons/nnz/live-stream';
import Mic from '~icons/nnz/mic';
import MessageAlert from '~icons/nnz/message-bubble-alert';
import MovieClap from '~icons/nnz/movie-clap';
import NoteEighthPair from '~icons/nnz/note-eighth-pair';
import PictureInPicture from '~icons/nnz/picture-in-picture';
import Pulse from '~icons/nnz/pulse';
import Books from '~icons/nnz/books';
import BulletList from '~icons/nnz/bullet-list';
import Quotes from '~icons/nnz/quotes';
import Settings from '~icons/nnz/settings';
import Smile from '~icons/nnz/smile';
import Speaker from '~icons/nnz/speaker';
import SplitBranch from '~icons/nnz/split-branch';
import Terminal from '~icons/nnz/terminal';
import Timer from '~icons/nnz/timer';
import Tv from '~icons/nnz/tv';
import Users from '~icons/nnz/users';
import WaveForm from '~icons/nnz/wave-form';
import Lightning from '~icons/nnz/lightning';
import ChatDisabled from '~icons/nnz/chat-disabled';
import EmailReceived from '~icons/nnz/email-received';
import Flag from '~icons/nnz/flag';
import Hammer from '~icons/nnz/hammer';
import MessageCheck from '~icons/nnz/message-bubble-check';
import MessageRemove from '~icons/nnz/message-bubble-remove';
import ShieldAlert from '~icons/nnz/shield-alert';
import StairsUp from '~icons/nnz/stairs-up';

import { merge } from '@/lib/array';

// Which sidebar a page belongs to. A route says it in meta.navMode; a route without it sits in the dashboard.
export type NavMode = 'dashboard' | 'admin' | 'settings';

export type NavEntry = {
  // The route name of the page. An entry shows only when this route exists.
  route: string;
  // Words key under frame.nav.
  label: string;
  icon: Component;
  // One of the four entries the phone bottom bar keeps in reach.
  bottom?: boolean;
  // The tablet rail keeps it in reach too, beside the bottom entries.
  rail?: boolean;
  // Current only on its own route, not on the routes named after it (the first settings page shares a prefix with the rest).
  exact?: boolean;
  // The action key that lets a person read the page. Without it the entry shows for everyone.
  action?: string;
  // The action key that hides the entry when the person holds it (the viewer chat gives way to the operator chat).
  unless?: string;
  // The way back out of a sidebar: it never hides, and leads to the first page the person may open.
  back?: boolean;
  // The start page of a sidebar: it stands above the entries that follow in label order.
  first?: boolean;
  // The entry opens another sidebar: it shows when the person may read a gated page there.
  opens?: NavMode;
};

export type NavGroup = {
  key: string;
  entries: readonly NavEntry[];
};

// The streamer dashboard groups, from the page list (spec frontend-vue-components.md section 4; mockup base/shell.js NAV).
export const dashboardNav: readonly NavGroup[] = [
  {
    key: 'home',
    entries: [
      {
        route: 'dashboard-home',
        label: 'home',
        icon: Home,
        action: 'dashboard:read',
        bottom: true,
      },
    ],
  },
  {
    key: 'people',
    entries: [
      {
        route: 'dashboard-people',
        label: 'people',
        icon: Users,
        action: 'community:read',
      },
    ],
  },
  {
    key: 'live',
    entries: [
      {
        route: 'dashboard-chat',
        label: 'chat',
        icon: ChatMessages,
        action: 'chat:read',
        bottom: true,
      },
      {
        route: 'dashboard-viewer-chat',
        label: 'viewerChat',
        icon: ChatBubble,
        action: 'chat:viewer:read',
        unless: 'chat:read',
      },
      {
        route: 'dashboard-stream',
        label: 'stream',
        icon: LiveStream,
        action: 'stream:read',
        bottom: true,
      },
      {
        route: 'dashboard-analytics',
        label: 'analytics',
        icon: ChartLine,
        action: 'analytics:read',
      },
      {
        route: 'dashboard-polls',
        label: 'polls',
        icon: BarChart,
        action: 'live-ops:polls:read',
      },
      {
        route: 'dashboard-events',
        label: 'events',
        icon: Pulse,
        action: 'dashboard:read',
      },
      {
        route: 'dashboard-obs',
        label: 'obs',
        icon: MovieClap,
        action: 'obs:scene:read',
      },
      {
        route: 'dashboard-vtube-studio',
        label: 'vtubeStudio',
        icon: Smile,
        action: 'vts:config:read',
      },
    ],
  },
  {
    // The moderation pages sit in the main sidebar, so a moderator sees every tool they hold at a glance.
    key: 'moderation',
    entries: [
      navEntry('dashboard-settings-spam-defense', 'settingsPages.spamDefense', ShieldAlert),
      navEntry('dashboard-settings-spam-catches', 'settingsPages.spamCatches', MessageAlert),
      navEntry('dashboard-settings-automod', 'settingsPages.automod', MessageCheck),
      navEntry('dashboard-settings-chat-filters', 'settingsPages.chatFilters', MessageRemove),
      navEntry('dashboard-settings-blocked-terms', 'settingsPages.blockedTerms', ChatDisabled),
      navEntry('dashboard-settings-banned', 'settingsPages.banned', Hammer),
      navEntry('dashboard-settings-unban-requests', 'settingsPages.unbanRequests', EmailReceived),
      navEntry('dashboard-settings-reports', 'settingsPages.reports', Flag),
      navEntry('dashboard-settings-escalation', 'settingsPages.escalation', StairsUp),
    ],
  },
  {
    key: 'musicVoice',
    entries: [
      {
        route: 'dashboard-music',
        label: 'music',
        icon: NoteEighthPair,
        action: 'music:config:read',
      },
      {
        route: 'dashboard-tts',
        label: 'tts',
        icon: WaveForm,
        action: 'tts:config:read',
      },
      {
        route: 'dashboard-media-share',
        label: 'mediaShare',
        icon: Tv,
        action: 'media:read',
      },
      {
        route: 'dashboard-sounds',
        label: 'sounds',
        icon: Speaker,
        action: 'sounds:read',
      },
    ],
  },
  {
    key: 'build',
    entries: [
      {
        route: 'dashboard-commands',
        label: 'commands',
        icon: Terminal,
        action: 'commands:read',
        bottom: true,
      },
      {
        route: 'dashboard-triggers-timers',
        label: 'triggersTimers',
        icon: Timer,
        action: 'timers:read',
      },
      {
        route: 'dashboard-voice-triggers',
        label: 'voiceTriggers',
        icon: Mic,
        action: 'voicetriggers:read',
      },
      {
        route: 'dashboard-pick-lists',
        label: 'pickLists',
        icon: BulletList,
        action: 'picklists:read',
      },
      {
        route: 'dashboard-event-responses',
        label: 'eventResponses',
        icon: Lightning,
        action: 'eventresponses:read',
      },
      {
        route: 'dashboard-pipelines',
        label: 'pipelines',
        icon: SplitBranch,
        action: 'pipelines:read',
      },
      {
        route: 'dashboard-overlays',
        label: 'overlays',
        icon: PictureInPicture,
        action: 'widget:read',
      },
      {
        route: 'dashboard-visual-editor',
        label: 'visualEditor',
        icon: Layers,
        action: 'widget:read',
      },
      {
        route: 'dashboard-scripts',
        label: 'scripts',
        icon: Code,
        action: 'code:script:author',
      },
      {
        route: 'dashboard-library',
        label: 'library',
        icon: Books,
        action: 'bundles:read',
      },
      {
        route: 'dashboard-gallery',
        label: 'gallery',
        icon: Grid,
        action: 'widget:read',
      },
    ],
  },
  {
    key: 'loyalty',
    entries: [
      {
        route: 'dashboard-channel-points',
        label: 'channelPoints',
        icon: Gem,
        action: 'reward:read',
      },
      {
        route: 'dashboard-economy',
        label: 'economy',
        icon: Coins,
        action: 'economy:catalog:read',
      },
      {
        route: 'dashboard-games',
        label: 'games',
        icon: Dices,
        action: 'games:session:read',
      },
      {
        route: 'dashboard-giveaways',
        label: 'giveaways',
        icon: Gift,
        action: 'giveaways:read',
      },
      {
        route: 'dashboard-quotes',
        label: 'quotes',
        icon: Quotes,
        action: 'quotes:read',
      },
      {
        route: 'dashboard-supporters',
        label: 'supporters',
        icon: Handshake,
        action: 'supporters:read',
      },
    ],
  },
  {
    key: 'setup',
    entries: [
      {
        route: 'dashboard-settings',
        label: 'settings',
        icon: Settings,
        opens: 'settings',
        rail: true,
      },
      // The page is about the signed-in person's own data, so it needs no role on the channel.
      navEntry('dashboard-settings-your-data', 'settingsPages.yourData', Locked),
    ],
  },
];

// A short way to write an entry for the sidebars that are not the streamer dashboard.
export function navEntry(route: string, label: string, icon: Component, exact = false) {
  return {
    route,
    label,
    icon,
    exact,
  } as const satisfies NavEntry;
}

// The way back out of the settings, admin and viewer sidebars. It names the dashboard home, but it never hides:
// a previewed viewer cannot open the home page, so the link leads to the first page that role can open.
export function backEntry(label: 'back.admin' | 'back.dashboard') {
  return {
    ...navEntry('dashboard-home', label, ArrowLeft),
    back: true,
  } as const satisfies NavEntry;
}

function groupOf(route: string): NavGroup | undefined {
  return dashboardNav.find((candidate) => candidate.entries.some((entry) => entry.route === route));
}

// The page is an entry of the streamer dashboard sidebar.
export function onSidebar(route: string): boolean {
  return groupOf(route) !== undefined;
}

// The sidebar group a dashboard page sits in, which its header names as the crumb. A group of one page (Home,
// People) names nothing: the crumb would only repeat the title.
export function crumbGroupOf(route: string): string | undefined {
  const group = groupOf(route);

  return group !== undefined && group.entries.length > 1
    ? group.key
    : undefined;
}

// The order a person lands in: home, then the viewer chat, then the rest of the dashboard sidebar as it stands.
export function landingOrder(): readonly NavEntry[] {
  const entries = dashboardNav.flatMap((group) => group.entries);
  const first = ['dashboard-home', 'dashboard-viewer-chat'];
  const preferred = first.flatMap((route) => entries.filter((entry) => entry.route === route));
  const rest = entries.filter((entry) => !first.includes(entry.route));

  return merge(preferred, rest);
}

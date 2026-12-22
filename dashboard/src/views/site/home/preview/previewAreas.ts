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

import { branchingPipelineId, pipelineIdOf, stepIdOf } from './replies/pipelines';
import { featherRewardId } from './replies/rewards';
import { widgetIdOf } from './replies/widgets';

const raidPipelineId = pipelineIdOf('Raid response');

// The product areas the home page shows, each as a real dashboard page. The hero has a tab for every area;
// each feature group below it shows the same area again, on another view of the page and without the sidebar.
export const previewAreas = [
  'editor',
  'widgets',
  'pipelines',
  'commands',
  'loyalty',
  'music',
  'analytics',
  'moderation',
  'platforms',
] as const;

export type PreviewArea = (typeof previewAreas)[number];

export type AreaPage = {
  // The dashboard path the capture page opens (dashboard/capture.html).
  path: string;
  // The overlay file whose code editor is open on the picture (the capture script opens it on top of the page).
  code?: string;
};

// The two pictures of an area: the hero tab (with the sidebar) and the feature group below it (without).
export type ShowcaseKind = 'hero' | 'group';

// The still picture of an area, photographed from the real page at 1920x1080 (see public/showcase/README.md).
export function showcaseImage(area: PreviewArea, kind: ShowcaseKind): string {
  return `/showcase/${area}-${kind}.webp`;
}

export const areaPages = {
  editor: {
    path: `/app/overlays?id=${widgetIdOf('Drop Game')}`,
    code: 'drop_game',
  },
  pipelines: {
    path: `/app/pipelines/${raidPipelineId}?step=${stepIdOf('Raid response', 'play_tts')}`,
  },
  moderation: { path: '/app/settings/spam-defense' },
  widgets: { path: `/app/overlays?id=${widgetIdOf('Now Playing')}` },
  analytics: { path: '/app/analytics?view=chat' },
  commands: { path: '/app/commands?command=hello' },
  loyalty: { path: `/app/channel-points?reward=${featherRewardId}` },
  music: { path: '/app/music' },
  platforms: { path: '/app/settings/integrations' },
} as const satisfies Record<PreviewArea, AreaPage>;

export type GroupPage = AreaPage & {
  // The folder of the page in dashboard/src/views/dashboard, which the group links to on GitHub.
  source: string;
};

// The wide preview of a feature group: another view of the same page than the hero shows.
export const groupPages = {
  editor: {
    path: `/app/overlays?id=${widgetIdOf('Raid Recap')}`,
    code: 'raid_recap',
    source: 'overlays',
  },
  pipelines: {
    path: `/app/pipelines/${branchingPipelineId}?step=big-raid-shoutout`,
    source: 'pipelines',
  },
  moderation: {
    path: '/app/settings/escalation',
    source: 'settings/escalation',
  },
  widgets: {
    path: `/app/overlays?id=${widgetIdOf('Event Ticker')}`,
    source: 'overlays',
  },
  // The overview: the page with the most on it stands behind the home page's analytics screen (Stoney, 2026-12-22:
  // "it needs to be better dressed up").
  analytics: {
    path: '/app/analytics',
    source: 'analytics',
  },
  commands: {
    path: '/app/commands?command=socials',
    source: 'commands',
  },
  loyalty: {
    path: '/app/economy?view=catalog&catalog=sample-item-0',
    source: 'economy',
  },
  music: {
    path: '/app/tts',
    source: 'tts',
  },
  platforms: {
    path: '/app/obs',
    source: 'obs',
  },
} as const satisfies Record<PreviewArea, GroupPage>;

// One more picture of an area's page, in another state (<area>-<name>-page.webp). The home page fades between an
// area's frames, so the page under a demo follows the demo.
export type PageFrame = AreaPage & { area: PreviewArea; name: string };

// The commands page with each command the home page lets a visitor send open in turn.
export const pageFrames = ['socials', 'so', 'deaths', 'love'].map((name) =>
  ({
    area: 'commands',
    name,
    path: `/app/commands?command=${name}`,
  }) as const satisfies PageFrame);

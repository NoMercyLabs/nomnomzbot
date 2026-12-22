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

import '@/styles/main.css';

import { applyAccent, defaultAccent } from '@/lib/accent';
import { keysOf, merge } from '@/lib/array';
import { featurePages, type FeatureKey } from '@/views/site/features/components/featurePages';
import { startLocale } from '@/i18n';

import { extraReplies, startFakeApi, type FakeReply, type Json } from './fakeApi';
import { channelPath, get, list, minutesAgo, one } from './replies/shape';
import { createPreviewApp, type PreviewApp } from './previewApp';
import {
  areaPages,
  groupPages,
  pageFrames,
  previewAreas,
  type AreaPage,
  type PreviewArea,
  type ShowcaseKind,
} from './previewAreas';

// Development only (capture.html). Draws the page of one showcase view into the whole window, with the same sample
// answers the home page uses, so a screenshot of the window is the picture the home page then shows.
// `window.showcase.draw(area, kind)` draws a view and answers when it has settled; `window.showcase.views` lists them.
export type CaptureKind = ShowcaseKind;

const settleMs = 3500;
let current: PreviewApp | null = null;

// What the code editor reads for one overlay. The capture script reads these from the repository.
export type EditorData = {
  source: string;
  types: string;
  samples: Json;
  // The settings form of the source, when it is not one of the bot's own overlays.
  schema?: Json;
};

function useEditorData({
  source,
  types,
  samples,
  schema,
}: EditorData): void {
  const project = {
    files: { 'index.vue': source },
    manifest: {
      entry: 'index.vue',
      kind: 'widget',
      framework: 'vue',
    },
  };
  const version = {
    id: 'sample-version',
    versionNumber: 1,
    buildStatus: 'succeeded',
    createdAt: minutesAgo(90),
  };
  const replies: FakeReply[] = [
    get(`${channelPath}/widgets/*/project`, one(project)),
    get(`${channelPath}/widgets/*/versions`, list([version])),
    get(`${channelPath}/widgets/test-event/samples`, { status: 'ok', data: samples }),
    get('/api/v1/code-scripts/libraries', one([])),
    {
      method: 'GET',
      path: '/api/v1/sdk/types.d.ts',
      body: () => types,
    },
  ];

  if (schema) {
    replies.push(get(`${channelPath}/widgets/*/settings-schema`, {
      status: 'ok',
      data: schema,
      args: [],
    }));
  }

  extraReplies.splice(0, extraReplies.length, ...replies);
}

function pageOf(area: PreviewArea, kind: CaptureKind, frame?: string): AreaPage {
  const framed = pageFrames.find((entry) => entry.area === area && entry.name === frame);

  if (framed)
    return framed;

  return kind === 'hero'
    ? areaPages[area]
    : groupPages[area];
}

async function draw(area: PreviewArea, kind: CaptureKind, frame?: string): Promise<string> {
  const page = pageOf(area, kind, frame);

  // The hero view carries the sidebar, like the picture under the hero; the group views do not, like theirs.
  const preview = await open(page.path, kind === 'hero');

  if ('code' in page) {
    await preview.router.push(`${page.path}&code=open`);
  }

  await settle();

  return page.path;
}

// The page of one feature of the features page, without the sidebar.
async function drawFeature(feature: FeatureKey): Promise<string> {
  await open(featurePages[feature], false);
  await settle();

  return featurePages[feature];
}

async function open(path: string, withSidebar: boolean): Promise<PreviewApp> {
  current?.app.unmount();
  current = createPreviewApp(path, withSidebar);
  current.app.mount('#capture');
  await current.router.isReady();

  return current;
}

async function settle(): Promise<void> {
  // A page may focus its search box when it opens; a still picture has no blinking cursor.
  const blur = window.setInterval(() => {
    if (document.activeElement instanceof HTMLElement) {
      document.activeElement.blur();
    }
  }, 250);

  await new Promise((resolve) => window.setTimeout(resolve, settleMs));
  window.clearInterval(blur);
}

applyAccent(defaultAccent);
startFakeApi();
await startLocale();

type CaptureView = {
  area: PreviewArea;
  kind: CaptureKind;
  frame?: string;
};

// Every picture to take: the two views of each area, then each area's frames (drawn as its group view, no sidebar).
const views: readonly CaptureView[] = merge(
  previewAreas.flatMap((area) => [
    { area, kind: 'hero' as const },
    { area, kind: 'group' as const },
  ]),
  pageFrames.map((entry) => ({
    area: entry.area,
    kind: 'group' as const,
    frame: entry.name,
  })),
);

Object.assign(window, {
  showcase: {
    draw,
    drawFeature,
    features: keysOf(featurePages),
    views,
    useEditorData,
  },
});

document.documentElement.dataset.captureReady = 'true';

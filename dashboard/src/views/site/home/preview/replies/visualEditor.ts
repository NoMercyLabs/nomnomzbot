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

import type { FakeReply } from '../fakeApi';
import { channelPath, get, list, one } from './shape';
import { widgetIdOf } from './widgets';

type Box = {
  name: string;
  inputKind: string;
  x: number;
  y: number;
  width: number;
  height: number;
  widget?: string;
};

const canvas = { width: 1920, height: 1080 } as const;

// The Coding scene of the sample channel: the code editor fills the canvas, the camera sits in the corner and
// the overlays (the widgets of the sample channel) frame it.
const coding = [
  {
    name: 'Code Editor',
    inputKind: 'window_capture',
    x: 0,
    y: 0,
    width: 1920,
    height: 1080,
  },
  {
    name: 'Webcam',
    inputKind: 'dshow_input',
    x: 1480,
    y: 700,
    width: 400,
    height: 300,
  },
  {
    name: 'Now Playing',
    inputKind: 'browser_source',
    x: 40,
    y: 900,
    width: 620,
    height: 120,
    widget: 'Now Playing',
  },
  {
    name: 'Chat Box',
    inputKind: 'browser_source',
    x: 1480,
    y: 40,
    width: 400,
    height: 620,
    widget: 'Chat Box',
  },
  {
    name: 'Event Ticker',
    inputKind: 'browser_source',
    x: 0,
    y: 1040,
    width: 1920,
    height: 40,
    widget: 'Event Ticker',
  },
] as const satisfies readonly Box[];

function layoutItem(box: Box, index: number) {
  return {
    sceneItemId: index + 1,
    sourceName: box.name,
    inputKind: box.inputKind,
    isGroup: false,
    enabled: true,
    locked: box.name === 'Code Editor',
    blendMode: 'OBS_BLEND_NORMAL',
    transform: {
      positionX: box.x,
      positionY: box.y,
      scaleX: 1,
      scaleY: 1,
      rotation: 0,
      alignment: 5,
      boundsType: 'OBS_BOUNDS_NONE',
      boundsAlignment: 0,
      boundsWidth: 0,
      boundsHeight: 0,
      cropLeft: 0,
      cropTop: 0,
      cropRight: 0,
      cropBottom: 0,
      sourceWidth: box.width,
      sourceHeight: box.height,
      width: box.width,
      height: box.height,
    },
    children: null,
    widgetId: box.widget === undefined
      ? null
      : widgetIdOf(box.widget),
    filters: null,
    color: null,
  } as const satisfies object;
}

const layout = {
  canvas,
  currentProgramScene: 'Coding',
  scenes: [{
    name: 'Coding',
    items: coding.map(layoutItem),
    filters: null,
  }],
  sceneCollection: 'Crumb TV',
  unavailable: null,
} as const;

// The editor opens a page behind the visual-editor flag; the platform has it on for the sample channel.
const flags = [{ key: 'visual-editor', enabled: true }] as const;

// The code of each overlay in the layout; the editor reads it to draw the overlay on the canvas.
const project = {
  files: { 'index.vue': '<template>\n  <div class="crumb">Crumb TV</div>\n</template>\n' },
  manifest: {
    entry: 'index.vue',
    kind: 'widget',
    framework: 'vue',
  },
} as const;

// A real build is the overlay's compiled code. The sample has none, so each overlay on the canvas shows the
// picture that was taken of the real overlay (public/brand/live).
const pictures = [
  ['Now Playing', 'now_playing'],
  ['Chat Box', 'chat_box'],
  ['Event Ticker', 'event_ticker'],
] as const;

function build(url: URL): string {
  const id = url.pathname.split('/').at(-2);
  const [, picture] = pictures.find(([name]) => widgetIdOf(name) === id) ?? pictures[0];

  return [
    'const picture = new Image();',
    `picture.src = "/brand/live/${picture}.webp";`,
    'picture.style.cssText = "position:fixed;inset:0;width:100%;height:100%;object-fit:contain";',
    'document.body.append(picture);',
  ].join('\n');
}

export const visualEditorReplies: FakeReply[] = [
  {
    method: 'GET',
    path: `${channelPath}/widgets/*/build`,
    body: build,
  },
  get(`${channelPath}/client-flags`, list(flags)),
  get(`${channelPath}/obs/scene-layout`, one(layout)),
  get(`${channelPath}/widgets/*/project`, one(project)),
  get(`${channelPath}/widgets/test-event/samples`, one({})),
];

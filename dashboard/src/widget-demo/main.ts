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

// One of the bot's real widgets, running live on made-up events, for a homepage frame (widget-demo.html). The widget
// file is the one the bot ships (Content/Widgets/Assets), compiled by Vite; around it are the editor preview's SDK
// stub and overlay theme, so it looks and moves as it does on stream. Stoney, 2026-12-09: "recreate the real
// widgets to be mocked". Address: /widget-demo.html?widget=chat_box&scene=commands&look=sticker
import * as Vue from 'vue';
import type { Component } from 'vue';

import { loadOverlayTheme } from '@/components/code-editor/preview/overlay-theme';

import { scenes } from './scenes';
import type { Step } from './scenes';

const widgets = import.meta.glob<{ default: Component }>(
  '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/*.vue',
);
const params = new URLSearchParams(location.search);
const widget = params.get('widget') ?? 'chat_box';
// Without a scene of its own a widget plays the scene named after it.
const scene = scenes[params.get('scene') ?? widget] ?? scenes[widget] ?? { steps: () => [] };
const settings = {
  overlayTheme: params.get('look') ?? 'sticker',
  edgeOffset: 24,
  ...scene.settings,
};
// A little air around what the widget paints, so nothing sits on the edge of the area the homepage shows.
const AIR = 8;
const LENGTH = /-?\d+(\.\d+)?px/g;
const drawn = {
  left: Infinity,
  top: Infinity,
  right: -Infinity,
  bottom: -Infinity,
};

const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

function setGlobals(): void {
  Object.assign(window, {
    Vue,
    WIDGET_PREVIEW_STATS: null,
    WIDGET_PREVIEW_NOW_PLAYING: null,
    WIDGET_PREVIEW_QUEUE: null,
    WIDGET_ID: 'demo',
    WIDGET_TOKEN: 'demo',
    WIDGET_NAME: 'Demo',
    WIDGET_SETTINGS: settings,
    WIDGET_EVENT_SUBSCRIPTIONS: [],
    WIDGET_ASSETS: {},
  });
}

// The SDK is a static file (vite-plugins/widgetDemoSdk.ts): the bot's server allows only script-src 'self'.
function loadSdk(): Promise<void> {
  return new Promise((done, fail) => {
    const script = document.createElement('script');

    script.src = '/widget-demo-sdk.js';

    script.addEventListener('load', () =>
      done());

    script.addEventListener('error', () =>
      fail(new Error('The widget SDK did not load')));

    document.head.append(script);
  });
}

function addStyle(css: string): void {
  const style = document.createElement('style');

  style.textContent = css;
  document.head.append(style);
}

// The SDK stub hears events the way the editor sends them: a message to its own window.
function fire(step: Step): void {
  window.postMessage({ __nnzFire: { type: step.type, data: step.data } }, '*');
}

// How far an element paints outside its box: the largest offset plus blur plus spread of its shadows and drop
// shadows, and its outline. Measured in the element's own pixels, so its zoom scales it to the page's.
function reachOf(element: Element, style: CSSStyleDeclaration): number {
  const shadows = `${style.boxShadow} ${style.filter} ${style.textShadow}`;
  const lengths = (shadows.match(LENGTH) ?? [])
    .map((length) => Math.abs(Number.parseFloat(length)));
  const shadowReach = lengths.reduce((sum, length) => sum + length, 0);
  const offset = Math.abs(Number.parseFloat(style.outlineOffset) || 0);
  const outline = Number.parseFloat(style.outlineWidth) + offset;
  const zoom = (element as HTMLElement).currentCSSZoom ?? 1;

  return (Math.max(shadowReach, outline || 0) * zoom) + AIR;
}

// The homepage shows only the part of the overlay the widget draws in, wherever its anchor puts it, shadows
// included. The area only grows, so the frame never jumps while the widget's content comes and goes.
function reportDrawnArea(): void {
  for (const element of document.querySelectorAll('#app *')) {
    const box = element.getBoundingClientRect();

    // An empty box, or a layout box the size of the whole overlay, draws nothing of its own.
    const whole = box.width >= innerWidth * 0.95 && box.height >= innerHeight * 0.95;

    const style = getComputedStyle(element);
    const hidden = style.visibility === 'hidden' || style.opacity === '0' || style.display === 'none';

    if (box.width === 0 || box.height === 0 || whole || hidden) continue;

    const reach = reachOf(element, style);

    drawn.left = Math.min(drawn.left, box.left - reach);
    drawn.top = Math.min(drawn.top, box.top - reach);
    drawn.right = Math.max(drawn.right, box.right + reach);
    drawn.bottom = Math.max(drawn.bottom, box.bottom + reach);
  }

  if (drawn.right <= drawn.left) return;

  const area = {
    x: Math.max(0, drawn.left),
    y: Math.max(0, drawn.top),
    width: Math.min(innerWidth, drawn.right) - Math.max(0, drawn.left),
    height: Math.min(innerHeight, drawn.bottom) - Math.max(0, drawn.top),
  };

  parent.postMessage({ __nnzDemoArea: area, settled: hasSettled() }, location.origin);
}

// A widget's entrance is over this long after it first drew. The homepage swaps the picture for the live widget then,
// and scripts/measure-widget-areas.mjs takes that picture then, so both show the same look.
const SETTLED_MS = 1200;
let firstDrawn: number | null = null;

function hasSettled(): boolean {
  firstDrawn ??= performance.now();
  const settled = performance.now() - firstDrawn >= SETTLED_MS;

  document.documentElement.toggleAttribute('data-settled', settled);

  return settled;
}

async function play(): Promise<never> {
  for (;;) {
    for (const step of scene.steps()) {
      fire(step);
      await wait(step.after);
    }
  }
}

async function start(): Promise<void> {
  const file = Object.keys(widgets).find((path) => path.endsWith(`/${widget}.vue`));

  if (!file)
    throw new Error(`No widget named ${widget}`);

  setGlobals();
  const [theme] = await Promise.all([loadOverlayTheme(), loadSdk()]);

  // The public site build has no bot behind it, so the image optimizer (/api/v1/overlay/images) answers 404 for
  // every badge and avatar. There the widgets load each picture from its own address.
  if (import.meta.env.MODE === 'site') {
    window.NomNomz.image = (url) => url ?? '';
  }

  addStyle(theme);
  const { default: component } = await widgets[file]!();

  Vue.createApp(component).mount('#app');
  // How long one loop of the scene runs, so scripts/measure-widget-areas.mjs knows when the area is complete.
  const loopMs = scene.steps().reduce((sum, step) => sum + step.after, 0);

  document.documentElement.dataset.loopMs = String(loopMs);
  setInterval(reportDrawnArea, 400);
  await play();
}

void start();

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

// The document the sandboxed preview frame shows (server preview.js renderBundle and renderHtmlDirect): the
// WIDGET_* globals the overlay host injects, the SDK stub, the Vue runtime, then the widget.
import type { JsonValue } from '@/lib/json';

export type FrameGlobals = {
  WIDGET_PREVIEW_STATS: JsonValue | null;
  // The channel's real music, in the shape data.nowPlaying() and data.queue() answer; null answers the fixture.
  WIDGET_PREVIEW_NOW_PLAYING: JsonValue | null;
  WIDGET_PREVIEW_QUEUE: JsonValue | null;
  WIDGET_ID: string;
  WIDGET_TOKEN: string;
  WIDGET_NAME: string;
  WIDGET_SETTINGS: JsonValue;
  WIDGET_EVENT_SUBSCRIPTIONS: string[];
  WIDGET_ASSETS: Record<string, string>;
};

/** The scripts every frame starts with: the globals, for a Vue widget the Vue runtime, and the SDK stub. */
export type FrameScripts = {
  globals: FrameGlobals;
  sdk: string;
  vueRuntime: string | null;
};

/** A frame document and the number of its lines before the author's code, for mapping a stack line back. */
export type FrameDocument = {
  srcdoc: string;
  lineOffset: number;
};

const CLOSING_SCRIPT = /<\/script/gi;
const OPEN_ANGLE = /</g;
const HEAD_TAG = /<head[^>]*>/i;

// Inline <script> text must never contain its own closing tag.
function inlineScript(source: string): string {
  return `<script>${source.replace(CLOSING_SCRIPT, '<\\/script')}</script>`;
}

function globalsScript(globals: FrameGlobals): string {
  return Object.entries(globals)
    .map(([name, value]) => `window.${name}=${JSON.stringify(value).replace(OPEN_ANGLE, '\\u003c')};`)
    .join('');
}

// Vue comes before the SDK, as on the live page: the SDK makes the widget's settings reactive with it.
function headScripts(scripts: FrameScripts): string {
  const runtime = scripts.vueRuntime === null
    ? ''
    : inlineScript(scripts.vueRuntime);

  return inlineScript(globalsScript(scripts.globals)) + runtime + inlineScript(scripts.sdk);
}

function newlinesIn(text: string): number {
  return text.split('\n').length - 1;
}

// The base styles of the live overlay page (OverlayHostController), so nothing looks different on stream.
const PAGE_STYLE = 'html,body{margin:0;padding:0;background:transparent;overflow:hidden}#app{position:fixed;inset:0}';

/** A bundled widget, on the live page's base styles and overlay theme; the widget's own styles win over both. */
export function bundleDocument(
  scripts: FrameScripts,
  javascript: string,
  css: string,
  theme: string,
) {
  const styles = [PAGE_STYLE, theme, css].map((style) => `<style>${style}</style>`).join('');
  const before = '<!doctype html><html><head><meta charset="utf-8">' +
    `${styles}${headScripts(scripts)}</head><body>` +
    '<div id="app"></div><div id="root"></div><script type="module">';

  return {
    srcdoc: `${before}${javascript.replace(CLOSING_SCRIPT, '<\\/script')}</script></body></html>`,
    lineOffset: newlinesIn(before),
  } as const satisfies FrameDocument;
}

/** A vanilla HTML widget runs as written; the SDK goes in as early as the page allows. */
export function htmlDocument(scripts: FrameScripts, html: string) {
  const sdk = headScripts(scripts);
  const srcdoc = HEAD_TAG.test(html)
    ? html.replace(HEAD_TAG, (tag) =>
        tag + sdk)
    : sdk + html;

  return { srcdoc, lineOffset: newlinesIn(sdk) } as const satisfies FrameDocument;
}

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

// Runs a shipped overlay widget in a frame of a dev server page (capture-widgets.mjs, e2e/overlay-anchors.spec.ts).

export const harness = `<!doctype html><html><head><meta charset="utf-8">
<style>html,body{margin:0;background:transparent;overflow:hidden}</style></head><body></body></html>`;

// Runs in the page: builds the widget as the editor preview does and shows it in a frame. With `frameAddress` the
// frame is a served page of that address instead of a sandboxed one, so the widget can read the bot's files.
export async function renderInPage({ source, entry, settings, stats, frameAddress }) {
  const base = '/src/components/code-editor/preview/';
  const [bundler, toolchain, previewSdk, frameDocument, overlayTheme] = await Promise.all([
    import(`${base}bundler.ts`),
    import(`${base}toolchain.ts`),
    import(`${base}preview-sdk.ts`),
    import(`${base}frame-document.ts`),
    import(`${base}overlay-theme.ts`),
  ]);
  const [esbuild, sfc, sdk, theme, vueRuntime] = await Promise.all([
    toolchain.loadEsbuild(),
    toolchain.loadVueSfc(),
    previewSdk.loadPreviewSdk(),
    overlayTheme.loadOverlayTheme(),
    toolchain.loadVueRuntime(),
  ]);
  const files = { [entry]: source };
  const translate = (key) => key;
  const bundle = await bundler.bundleWidget({ esbuild, sfc, files, entry, translate });
  const globals = {
    WIDGET_PREVIEW_STATS: stats,
    WIDGET_ID: 'preview',
    WIDGET_TOKEN: 'preview',
    WIDGET_NAME: 'Preview',
    WIDGET_SETTINGS: settings,
    WIDGET_EVENT_SUBSCRIPTIONS: [],
    WIDGET_ASSETS: {},
  };
  // The preview SDK has no clip player. This one starts at once and shows nothing, so the clip cards come on screen
  // without Twitch's video servers. It stands here because the whole function is sent into the page.
  const clipPlayer = `;window.NomNomz.loadClipPlayer ??= async () => ({
    createClipController: (container, handlers) => ({
      play: async () => handlers.onPlaying(),
      stop() {}, pause() {}, resume() {}, seek() {}, setVolume() {},
      time: () => 0, volume: () => 0, position: () => 0, duration: () => 0,
      player: () => undefined,
    }),
  });`;
  const parts = { globals, sdk: sdk + clipPlayer, vueRuntime };
  const { srcdoc } = frameDocument.bundleDocument(parts, bundle.javascript, bundle.css, theme);

  window.__frameErrors = [];
  window.addEventListener('message', (event) => {
    const entry = event.data?.__nnzPreview;

    if (entry && (entry.kind === 'error' || (entry.kind === 'console' && entry.level === 'error')))
      window.__frameErrors.push(entry.message ?? entry.text);
  });
  document.querySelector('iframe')?.remove();

  const frame = document.createElement('iframe');

  frame.style.cssText = `position:fixed;left:0;top:0;width:100vw;height:100vh;border:0;
    background:transparent;color-scheme:light`;

  if (frameAddress) {
    window.__widgetDocument = srcdoc;
    frame.src = frameAddress;
  } else {
    frame.setAttribute('sandbox', 'allow-scripts');
    frame.srcdoc = srcdoc;
  }

  // The widget listens once its frame has loaded; an event sent before that is lost.
  await new Promise((resolve) => {
    frame.addEventListener('load', resolve, { once: true });
    document.body.append(frame);
  });
}

/** Runs in the page: sends one event to the widget. */
export function fire([type, data]) {
  document.querySelector('iframe').contentWindow.postMessage({ __nnzFire: { type, data } }, '*');
}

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

import { fileURLToPath, URL } from 'node:url';

import { defineConfig, type ProxyOptions } from 'vite';
import vue from '@vitejs/plugin-vue';
import vueDevTools from 'vite-plugin-vue-devtools';
import tailwindcss from '@tailwindcss/vite';
import { VitePWA } from 'vite-plugin-pwa';

import { botProxy } from './vite-plugins/botRoots';
import { designerIcons } from './vite-plugins/designerIcons';
import { esmInsteadOfUmd } from './vite-plugins/esmInsteadOfUmd';
import { hmrPageHost } from './vite-plugins/hmrPageHost';
import { legalPages } from './vite-plugins/legalPages';
import { strictLint } from './vite-plugins/strictLint';
import { siteMeta } from './vite-plugins/siteFiles';
import { widgetDemoSdk } from './vite-plugins/widgetDemoSdk';
import { siteDomain } from './vite.site.config';

// The bot the dev server talks to. NNZ_API points it at another bot, such as the live box, for real data:
// every save then changes that bot.
const api: string = process.env.NNZ_API ?? 'http://localhost:5080';

// The bot checks a refresh's Origin against the address it sees, and it sees this hop's scheme (http).
// Behind the https tunnel the browser sends https://, so every refresh was refused and each load asked
// for sign-in. A same-host origin is passed on with the hop's scheme; any other origin is left as it is.
const sameHostOrigin: NonNullable<ProxyOptions['configure']> = (proxy) => {
  proxy.on('proxyReq', (proxyReq, req) => {
    const origin: string | undefined = req.headers.origin;
    const host: string | undefined = req.headers.host;
    if (!origin || !host || !URL.canParse(origin) || new URL(origin).host !== host) return;

    // A login code is bound to the page's real origin (from its Referer), so it keeps the browser's one.
    if (req.url?.includes('/auth/web/exchange')) return;
    proxyReq.setHeader('origin', `${new URL(api).protocol}//${host}`);
  });
};

// A browser that carries the nnz_read_only=1 cookie (a test browser checking against the live box) cannot
// change it: every write stops here with a 404, and only sign-in passes. Other browsers are not touched.
// An audit script once clicked 37 "Delete message" buttons through this proxy.
const blockWrites: NonNullable<ProxyOptions['bypass']> = (req) => {
  const reads: boolean = req.method === 'GET' || req.method === 'HEAD' || req.method === 'OPTIONS';
  const readOnly: boolean = /(?:^|;\s*)nnz_read_only=1(?:;|$)/.test(req.headers.cookie ?? '');

  if (!readOnly || reads || req.url?.startsWith('/api/v1/auth/')) return;

  console.warn(`read only: refused ${req.method} ${req.url}`);

  return false;
};

// The bot's own paths (the roots in vite-plugins/botRoots.ts; botRoots.spec.ts keeps the two in step). A
// service worker never answers for them. Workbox copies these matchers into sw.js as text, so each one must
// carry everything it uses inside its own body (a constant defined out here would not exist there).
const isLivePath = ({ url }: { url: URL }): boolean =>
  /^\/(?:api|automation|editor|health|hubs|landing|oauth-relay|obs-bridge|overlay|voice-listener)(?:\/|$)/.test(
    url.pathname,
  );

const isEmojiFont = ({ url }: { url: URL }): boolean =>
  url.pathname.startsWith('/assets/noto-color-emoji-');

// The code editor's biggest files (Monaco's API, the Vue language worker, the strict rules): only an author opening the editor
// needs them, so they are cached on that first use instead of on every install.
const isEditorBundle = ({ url }: { url: URL }): boolean =>
  /^\/assets\/(?:editor\.api|vue\.worker|strict-lint\.worker)-/.test(url.pathname);

const isPage = ({ request }: { request: Request }): boolean => request.mode === 'navigate';

// https://vite.dev/config/
export default defineConfig({
  plugins: [
    esmInsteadOfUmd(),
    vue(),
    hmrPageHost(),
    widgetDemoSdk(),
    siteMeta(siteDomain),
    vueDevTools(),
    tailwindcss(),
    designerIcons(),
    legalPages(),
    strictLint(),
    VitePWA({
      // The page asks first; a new deploy shows a toast and the user picks the moment to reload.
      registerType: 'prompt',
      // The dev server serves the manifest too, so an install from it gets the dark splash and bars.
      devOptions: { enabled: true, type: 'module' },
      includeAssets: ['favicon.ico', 'apple-touch-icon-180x180.png'],
      manifest: {
        name: 'NomNomzBot',
        short_name: 'NomNomzBot',
        description: 'Run your stream bot: commands, events, overlays and chat in one dashboard.',
        start_url: '/',
        scope: '/',
        // standalone, not fullscreen: the phone's status bar and navigation buttons stay visible (Stoney,
        // 2026-11-08). Fullscreen stays one tap away in the profile menu.
        display: 'standalone',
        theme_color: '#121212',
        background_color: '#121212',
        icons: [
          { src: 'pwa-64x64.png', sizes: '64x64', type: 'image/png' },
          { src: 'pwa-192x192.png', sizes: '192x192', type: 'image/png' },
          { src: 'pwa-512x512.png', sizes: '512x512', type: 'image/png' },
          {
            src: 'maskable-icon-512x512.png',
            sizes: '512x512',
            type: 'image/png',
            purpose: 'maskable',
          },
        ],
      },
      workbox: {
        // Only the hashed build files are precached (cache-first; a new hash is a new URL). index.html is
        // left out on purpose: it names the current hashes, so it is fetched network-first below.
        globPatterns: ['**/*.{js,css,woff2,png,svg,ico}'],
        // The color emoji font is 5.8 MB: too big to fetch up front on every install, so it is cached on
        // first use instead (cache-first; its name carries a hash, so it never goes stale).
        // The editor's biggest files are cached on first use for the same reason (isEditorBundle).
        globIgnores: [
          '**/noto-color-emoji-*',
          '**/editor.api-*',
          '**/vue.worker-*',
          '**/strict-lint.worker-*',
          // Behind a flag that is off for almost every channel: fetched only when its page opens.
          '**/VisualEditorView-*',
          // The OBS setups that page loads (visual-editor/fixtures).
          '**/{aaoa,jakob,kitte,stoney}-*',
        ],
        navigateFallback: null,
        cleanupOutdatedCaches: true,
        runtimeCaching: [
          // Network only: live data, sign-in responses, the editor page and the health check.
          { urlPattern: isLivePath, handler: 'NetworkOnly' },
          {
            urlPattern: isEmojiFont,
            handler: 'CacheFirst',
            options: {
              cacheName: 'emoji-font',
              cacheableResponse: { statuses: [200] },
              expiration: { maxEntries: 8 },
            },
          },
          {
            urlPattern: isEditorBundle,
            handler: 'CacheFirst',
            options: {
              cacheName: 'code-editor',
              cacheableResponse: { statuses: [200] },
              expiration: { maxEntries: 8 },
            },
          },
          { urlPattern: isPage, handler: 'NetworkFirst', options: { cacheName: 'pages' } },
        ],
      },
    }),
  ],
  // The app, the page that runs one real widget live for the homepage (src/widget-demo), and the page that runs one
  // real dashboard page live for the features page (src/views/site/features/preview).
  build: {
    rollupOptions: {
      input: {
        main: fileURLToPath(new URL('./index.html', import.meta.url)),
        'widget-demo': fileURLToPath(new URL('./widget-demo.html', import.meta.url)),
        'feature-preview': fileURLToPath(new URL('./feature-preview.html', import.meta.url)),
      },
    },
  },
  // A worker is built apart from the page, with its own plugins.
  worker: { plugins: () => [esmInsteadOfUmd(), strictLint()] },
  // 5090 is the registered OAuth origin; the proxy keeps the refresh cookie same-origin.
  // xfwd tells the bot the address the browser used (a phone on the network is not localhost), so its
  // sign-in callback and its refresh origin check match that address.
  server: {
    port: 5090,
    strictPort: true,
    host: true,
    // The https tunnel to this dev server, so a phone signs in by redirect.
    allowedHosts: ['vue.nomnomz.bot', 'dev.nomnomz.bot'],
    // Every path the bot serves (vite-plugins/botRoots.ts) goes to the bot. The code editor page is an iframe
    // that must share the dashboard's origin (both sides check it), so /editor is on that list too.
    proxy: botProxy(api, { api: { configure: sameHostOrigin, bypass: blockWrites } }),
  },
  resolve: {
    alias: [
      { find: '@', replacement: fileURLToPath(new URL('./src', import.meta.url)) },
      // monaco-vim's browser build is a UMD file that calls require(); its ES module build is the one to load.
      // Its exports map hides that file, so the alias names it by path.
      {
        find: /^monaco-vim$/,
        replacement: fileURLToPath(new URL('./node_modules/monaco-vim/dist/index.mjs', import.meta.url)),
      },
      // monaco-vim asks for the old deep paths ("monaco-editor/esm/vs/editor/editor.api"); monaco-editor 0.58
      // exports them as "monaco-editor/editor/editor.api.js", the same module the editor itself loads.
      { find: /^monaco-editor\/esm\/vs\/(.+?)(?:\.js)?$/, replacement: 'monaco-editor/$1.js' },
    ],
  },
  // The code editor's web workers import these. Found only when a worker first loads, they made the dev
  // server re-bundle and reload the page in the middle of the first editor session; bundled up front they don't.
  // The Shiki modules are imported lazily by the editor's syntax colors, so they are listed here for the same reason.
  optimizeDeps: {
    include: [
      '@shikijs/core',
      '@shikijs/engine-javascript',
      '@shikijs/langs/vue',
      '@shikijs/monaco',
      '@volar/monaco/worker',
      // The widget preview's toolchain, imported when a preview first opens.
      '@vue/compiler-sfc',
      '@vue/compiler-dom',
      'entities/decode',
      'esbuild-wasm/esm/browser.js',
      '@vue/language-core',
      '@vue/language-service',
      'monaco-editor/editor/editor.worker.start.js',
      'typescript',
      'volar-service-typescript/lib/plugins/semantic.js',
      'vscode-uri',
    ],
  },
});

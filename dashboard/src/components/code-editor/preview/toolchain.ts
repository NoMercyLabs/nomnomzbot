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

// The preview's toolchain, loaded only when a widget preview opens and once per page: esbuild-wasm and the Vue
// SFC compiler from npm, the wasm binary served by Vite, never a CDN (server preview.js used esm.sh).
import type * as Esbuild from 'esbuild-wasm/esm/browser.js';

export type EsbuildApi = typeof Esbuild;

export type VueSfcApi = typeof import('@vue/compiler-sfc');

let esbuild: Promise<EsbuildApi> | null = null;
let vueSfc: Promise<VueSfcApi> | null = null;
let vueRuntime: Promise<string> | null = null;

async function startEsbuild(): Promise<EsbuildApi> {
  const [api, wasm] = await Promise.all([
    import('esbuild-wasm/esm/browser.js'),
    import('esbuild-wasm/esbuild.wasm?url'),
  ]);

  await api.initialize({ wasmURL: wasm.default, worker: true });

  return api;
}

// A failed load is dropped, so the next open retries instead of inheriting the failure.
function retryable<T>(load: () => Promise<T>, forget: () => void): Promise<T> {
  return load().catch((error: Error) => {
    forget();

    throw error;
  });
}

export function loadEsbuild(): Promise<EsbuildApi> {
  esbuild ??= retryable(startEsbuild, () => {
    esbuild = null;
  });

  return esbuild;
}

export function loadVueSfc(): Promise<VueSfcApi> {
  vueSfc ??= retryable(() => import('@vue/compiler-sfc'), () => {
    vueSfc = null;
  });

  return vueSfc;
}

const VUEUSE_FILES = {
  core: () => import('../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Vendor/vueuse-core.js?raw'),
  shared: () => import('../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Vendor/vueuse-shared.js?raw'),
} as const satisfies Record<string, () => Promise<{ default: string }>>;

/** The bot's own copy of VueUse, the one it builds a saved widget with. */
export async function loadVueUse(part: keyof typeof VUEUSE_FILES): Promise<string> {
  const file = await VUEUSE_FILES[part]();

  return file.default;
}

// The overlay's own Vue runtime (OverlayVueRuntimeController serves this file at /overlay/vue.js), inlined
// into the frame, so a widget previews on the Vue version it runs on in the stream.
export function loadVueRuntime(): Promise<string> {
  vueRuntime ??= retryable(
    async () => (await import('../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Vendor/vue.runtime.global.prod.js?raw')).default,
    () => {
      vueRuntime = null;
    },
  );

  return vueRuntime;
}

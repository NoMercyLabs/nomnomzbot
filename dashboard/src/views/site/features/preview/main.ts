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

import { startLocale } from '@/i18n';
import { applyAccent, defaultAccent } from '@/lib/accent';
import { lookup } from '@/lib/array';
import { startFakeApi } from '@/views/site/home/preview/fakeApi';
import { createPreviewApp } from '@/views/site/home/preview/previewApp';

import { featurePages } from '../components/featurePages';
import { askedFeature, readyNote } from './featureFrame';

// feature-preview.html: the real dashboard page of one feature, live on the sample channel, for the stage of the
// features page (Stoney, 2026-12-22: "why did things get all static?"). The features page names the feature in the
// address and, when the reader picks another one, in a message; the page then moves there without loading again.
const first = lookup(featurePages, new URLSearchParams(location.search).get('feature') ?? '');

applyAccent(defaultAccent);
startFakeApi();
await startLocale();

const preview = createPreviewApp(first ?? featurePages.overlays, false);

preview.app.mount('#preview');
await preview.router.isReady();
window.parent.postMessage(readyNote, location.origin);

window.addEventListener('message', (event: MessageEvent) => {
  const path = lookup(featurePages, askedFeature(event) ?? '');

  if (event.origin === location.origin && path !== undefined) {
    void preview.router.push(path);
  }
});

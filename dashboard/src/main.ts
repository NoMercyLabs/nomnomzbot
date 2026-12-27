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

import { createApp, effectScope } from 'vue';
import { createPinia } from 'pinia';
import { VueQueryPlugin } from '@tanstack/vue-query';

import App from './App.vue';
import './styles/main.css';
import { queryClient } from './api/queryClient';
import { i18n, startLocale } from './i18n';
import { useReadability } from './composables/useReadability';
import { useTheme } from './composables/useTheme';
import { applyAccent, defaultAccent } from './lib/accent';
import router from './router';
import { installScrollRestoration } from './router/scrollRestoration';

// The approved pink stands in until the channel color is known.
applyAccent(defaultAccent);
// The theme and the reading options of this device apply on every page, before the first one shows.
const pageLook = effectScope(true);

pageLook.run(useTheme);
pageLook.run(useReadability);

const app = createApp(App);

app.use(createPinia());
// The library adds its Vue DevTools panel in development builds only.
app.use(VueQueryPlugin, { queryClient, enableDevtoolsV6Plugin: true });
app.use(i18n);
installScrollRestoration(app, router);
app.use(router);

await startLocale();
app.mount('#app');

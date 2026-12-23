<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Your data: what the bot holds about you and what you can do with it. The page has five parts: a download of
// everything the bot holds about you, the consents you gave, your requests so far, whether the bot may use your
// data, and erasing it. Erasing is irreversible, so it opens only after the bot counts what it would destroy.
import SettingsPageFrame from '../components/SettingsPageFrame.vue';
import ConsentsPanel from './components/ConsentsPanel.vue';
import ErasePanel from './components/ErasePanel.vue';
import ExportPanel from './components/ExportPanel.vue';
import OptOutPanel from './components/OptOutPanel.vue';
import RequestsPanel from './components/RequestsPanel.vue';
</script>

<template>
  <SettingsPageFrame>
    <div data-view="your-data" class="flex flex-col gap-4">
      <ExportPanel />
      <ConsentsPanel />
      <RequestsPanel />
      <OptOutPanel />
      <ErasePanel />
    </div>
  </SettingsPageFrame>
</template>

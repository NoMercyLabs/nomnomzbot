<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One settings page. The sidebar entry picks which one (the route passes `view`); the page is its own screen,
// with no menu inside it.
import { computed } from 'vue';

import BasicsView from './BasicsView.vue';
import SettingsPageFrame from './components/SettingsPageFrame.vue';
import EngagementView from './EngagementView.vue';
import PersonalityView from './PersonalityView.vue';
import ReadabilityView from './ReadabilityView.vue';

type SettingsPageKey = 'readability' | 'basics' | 'personality' | 'engagement';

const props = defineProps<{ view: SettingsPageKey }>();

// The page title is the sidebar entry's own word; each route names it in its meta.titleKey. The router waits for this
// file with all four in it: loaded one by one, a page stayed blank until its own code arrived.
const pages = {
  readability: ReadabilityView,
  basics: BasicsView,
  personality: PersonalityView,
  engagement: EngagementView,
} as const;

const page = computed(() => pages[props.view]);
</script>

<template>
  <SettingsPageFrame>
    <component :is="page" />
  </SettingsPageFrame>
</template>

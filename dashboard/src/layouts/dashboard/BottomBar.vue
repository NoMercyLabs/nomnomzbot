<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { splitBottomBar, type NavSplit } from './bottomBarSplit';
import MorePages from './MorePages.vue';
import NavTab from './NavTab.vue';
import { tabLabelOf, useNavigation } from './useNavigation';

const { t } = useI18n();
const { entries, isCurrent, linkTo } = useNavigation();

// The pages a thumb needs most stay in the bar; the rest open in the sheet.
const split = computed<NavSplit>(() => splitBottomBar(entries.value));
</script>

<template>
  <nav
    data-slot="bottom-bar"
    :aria-label="t('frame.nav.label')"
    class="flex flex-none items-stretch justify-around border-t border-sidebar-border bg-sidebar p-1 text-sidebar-foreground"
  >
    <NavTab
      v-for="entry in split.bar"
      :key="entry.route"
      :icon="entry.icon"
      :label="tabLabelOf(entry)"
      :variant="isCurrent(entry) ? 'secondary' : 'ghost'"
      :to="linkTo(entry)"
      :aria-current="isCurrent(entry) ? 'page' : undefined"
      class="flex-1"
    />
    <MorePages v-if="split.sheet.length" :entries="split.sheet" edge="down" class="flex-1" />
  </nav>
</template>

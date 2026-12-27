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

import { splitRail, type NavSplit } from './bottomBarSplit';
import MorePages from './MorePages.vue';
import NavTab from './NavTab.vue';
import { tabLabelOf, useNavigation } from './useNavigation';

const { t } = useI18n();
const { entries, isCurrent, linkTo } = useNavigation();

const split = computed<NavSplit>(() => splitRail(entries.value));
</script>

<template>
  <!-- The rail for 600 to 1023 px: the shadcn sidebar is not used here, its small-screen sheet has an English title.
       A short list with names, because a touch screen has no tooltip to name an icon. -->
  <nav
    data-slot="nav-rail"
    :aria-label="t('frame.nav.label')"
    class="flex h-svh w-20 flex-none flex-col gap-1 overflow-y-auto border-r border-sidebar-border bg-sidebar p-1 text-sidebar-foreground"
  >
    <!-- The current page is a soft accent tile (owner 2026-10-14). -->
    <NavTab
      v-for="entry in split.bar"
      :key="entry.route"
      :icon="entry.icon"
      :label="tabLabelOf(entry)"
      variant="ghost"
      :to="linkTo(entry)"
      :aria-current="isCurrent(entry) ? 'page' : undefined"
      class="w-full"
      :class="isCurrent(entry) && 'bg-primary/15 text-primary hover:bg-primary/20 hover:text-primary'"
    />
    <MorePages v-if="split.sheet.length" :entries="split.sheet" edge="left" class="w-full" />
  </nav>
</template>

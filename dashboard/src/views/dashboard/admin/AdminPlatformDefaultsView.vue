<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The platform's defaults: what a channel follows until it sets its own value. One section per kind of
// default, each its own PanelCard component (a new kind is one component added below). Every change shows
// the counted blast radius first; the queries share the ['admin', 'platform-defaults'] prefix.
import { type Component, useTemplateRef } from 'vue';

import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import { Button } from '@/components/ui/button';
import { useWheelSideways } from '@/composables/useWheelSideways';
import { scrollMotion } from '@/lib/motion';

import PlatformActionDefaults from './components/PlatformActionDefaults.vue';
import PlatformBuiltinReplyDefaults from './components/PlatformBuiltinReplyDefaults.vue';
import PlatformEventResponseDefaults from './components/PlatformEventResponseDefaults.vue';
import PlatformTtsVoiceDefault from './components/PlatformTtsVoiceDefault.vue';

// The sections in page order; on a phone the sticky menu below scrolls to each one.
const sections: { key: string; component: Component }[] = [
  { key: 'actions', component: PlatformActionDefaults },
  { key: 'replies', component: PlatformBuiltinReplyDefaults },
  { key: 'events', component: PlatformEventResponseDefaults },
  { key: 'voice', component: PlatformTtsVoiceDefault },
];

const jumpMenu = useTemplateRef<HTMLElement>('jumpMenu');

useWheelSideways(jumpMenu);

function jumpTo(key: string): void {
  document.querySelector(`[data-section="${key}"]`)?.scrollIntoView({ behavior: scrollMotion(), block: 'start' });
}
</script>

<template>
  <PageHeader
    :title="$t('dashboard.admin.platformDefaults.title')"
    :crumb="$t('dashboard.admin.platformDefaults.crumb')"
  />
  <PageBody data-page-body>
    <p class="text-sm text-muted-foreground">
      {{ $t("dashboard.admin.platformDefaults.explain") }}
    </p>
    <nav
      ref="jumpMenu"
      data-jump-menu
      :aria-label="$t('dashboard.admin.spamDefaults.jumpTo')"
      class="sticky top-0 z-10 -mx-4 flex gap-2 overflow-x-auto scrollbar-none bg-background px-4 py-2 md:hidden"
    >
      <Button
        v-for="section in sections"
        :key="section.key"
        type="button"
        variant="outline"
        class="shrink-0"
        :data-jump="section.key"
        @click="jumpTo(section.key)"
      >
        {{ $t(`dashboard.admin.platformDefaults.${section.key}.title`) }}
      </Button>
    </nav>
    <section
      v-for="section in sections"
      :key="section.key"
      :data-section="section.key"
      class="scroll-mt-14"
    >
      <component :is="section.component" />
    </section>
  </PageBody>
</template>

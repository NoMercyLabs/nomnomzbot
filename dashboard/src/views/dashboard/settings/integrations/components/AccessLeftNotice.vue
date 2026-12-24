<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What the streamer still has to do after all access is taken back. It stays on the page, because the list
// is work to do at other services and a toast would be gone before the first one is done.
import { computed, onMounted, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';

import type { AccessLeft } from '@/api/integrations';
import InlineNotice from '@/components/layout/InlineNotice.vue';

const props = defineProps<{ left: AccessLeft }>();

const { t, te } = useI18n();
const words = 'dashboard.settings.integrations.revokeAll';

// Everything not listed here is a supporter source, which holds a webhook or a key at the service.
const stepOf = new Map<string, string>([
  ['spotify', 'app'],
  ['patreon', 'app'],
  ['shopify', 'app'],
  ['treatstream', 'app'],
  ['azure_tts', 'voiceKey'],
  ['elevenlabs', 'voiceKey'],
  ['vts', 'vts'],
  ['discord_server', 'discord_server'],
]);

function nameOf(id: string): string {
  const path = [`${words}.names.${id}`, `dashboard.supporters.connections.sources.${id}`].find((key) => te(key));

  return path
    ? t(path)
    : id.replaceAll('_', ' ');
}

const groups = computed(() => [
  { id: 'notEnded', lines: props.left.notEnded.map(nameOf) },
  { id: 'refused', lines: props.left.refused.map(nameOf) },
  {
    id: 'byHand',
    lines: props.left.removeByHand.map((id) => t(`${words}.steps.${stepOf.get(id) ?? 'source'}`, { name: nameOf(id) })),
  },
].filter((group) => group.lines.length > 0));

// The notice appears under the button, which can sit at the edge of the window.
const root = useTemplateRef('root');

onMounted(() => {
  root.value?.scrollIntoView({ block: 'nearest' });
});
</script>

<template>
  <div ref="root" data-slot="access-left">
    <InlineNotice tone="warning" :title="$t('dashboard.settings.integrations.revokeAll.left.title')">
      <div class="grid gap-3">
        <section
          v-for="group in groups"
          :key="group.id"
          class="grid gap-1"
          :data-access-left="group.id"
        >
          <p class="m-0">{{ $t(`dashboard.settings.integrations.revokeAll.left.${group.id}`) }}</p>
          <ul class="m-0 grid list-disc gap-0.5 pl-4.5">
            <li v-for="line in group.lines" :key="line">{{ line }}</li>
          </ul>
        </section>
      </div>
    </InlineNotice>
  </div>
</template>

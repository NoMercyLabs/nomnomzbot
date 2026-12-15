<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Six starter commands for a channel with none. One click saves the card's command through the same create
// call as the New command dialog; the reply is plain text the streamer edits afterwards. Sorted by word.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCreateCommand } from '@/api/commands';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText } from '@/lib/errors';

const STARTERS = ['discord', 'hydrate', 'lurk', 'rules', 'schedule', 'socials'] as const;

const emit = defineEmits<{ created: [name: string] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const create = useCreateCommand(channelId);
const error = ref<string | undefined>(undefined);

async function add(name: (typeof STARTERS)[number]): Promise<void> {
  error.value = undefined;

  try {
    await create.mutateAsync({
      name,
      tier: 'template',
      templateResponse: t(`dashboard.commands.starters.${name}.reply`),
    });
  } catch (failure) {
    error.value = errorText(failure, t);

    return;
  }

  emit('created', name);
}
</script>

<template>
  <section data-starter-cards class="flex flex-col gap-3 px-4 py-3">
    <p class="text-sm text-muted-foreground">{{ $t("dashboard.commands.starters.intro") }}</p>
    <ul class="grid gap-2 sm:grid-cols-2">
      <li v-for="name in STARTERS" :key="name" class="flex">
        <Button
          type="button"
          variant="outline"
          data-starter-card
          :data-starter-name="name"
          :disabled="create.isPending.value"
          class="h-auto! min-w-0 flex-1 flex-col items-start gap-1! whitespace-normal px-3! py-2 text-left"
          @click="add(name)"
        >
          <span class="text-sm font-medium">{{ `!${name}` }}</span>
          <span class="text-xs font-normal text-muted-foreground">{{
            $t(`dashboard.commands.starters.${name}.reply`)
          }}</span>
        </Button>
      </li>
    </ul>
    <InlineNotice v-if="error" tone="error" data-starter-error>{{ error }}</InlineNotice>
  </section>
</template>

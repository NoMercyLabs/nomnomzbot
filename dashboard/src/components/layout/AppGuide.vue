<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// How to get a client ID and secret, above every form that asks for them: where to go, what to select, and the
// redirect address to paste, with a copy button. With an app already saved the steps start folded.
import { useQuery } from '@tanstack/vue-query';
import { computed, ref } from 'vue';
import ArrowUpRight from '~icons/nnz/arrow-up-right';
import ChevronDown from '~icons/nnz/chevron-down';

import { setupWizardQuery } from '@/api/setup';
import { appGuideOf, botOriginOf, redirectOriginOf } from '@/components/layout/appGuides';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';

const props = defineProps<{
  provider: string;
  // An app is already saved.
  saved?: boolean;
  // The admin form also asks for an API key or a bot token.
  admin?: boolean;
}>();

const shown = ref(!props.saved);
const steps = computed(() => appGuideOf(props.provider, props.admin));
const wizard = useQuery(setupWizardQuery);
// A setup step names the address its provider accepts: on plain http Twitch takes only localhost, so the
// Twitch step's address is not the one for the other providers.
const botOrigin = computed(() => {
  const all = wizard.data.value?.steps ?? [];
  const ownKey = props.provider === 'twitch'
    ? 'twitch_app'
    : props.provider;
  const own = all.filter((step) => step.key === ownKey);
  const others = all.filter((step) => step.key !== 'twitch_app');

  return botOriginOf(own) ?? botOriginOf(others) ?? botOriginOf(all);
});
const origin = computed(() => redirectOriginOf(props.provider, botOrigin.value));
</script>

<template>
  <div v-if="steps.length > 0" data-slot="app-guide" class="flex flex-col items-start gap-3">
    <Button
      v-if="saved"
      type="button"
      variant="outline"
      size="sm"
      data-action="toggle-guide"
      :aria-expanded="shown"
      @click="shown = !shown"
    >
      {{ shown ? $t('common.appGuide.hide') : $t('common.appGuide.show') }}
      <ChevronDown class="size-4" :class="shown && 'rotate-180'" aria-hidden="true" />
    </Button>
    <ol v-if="shown" class="m-0 flex w-full list-none flex-col gap-4 p-0 text-sm">
      <li v-for="(step, index) in steps" :key="step.key" class="flex gap-3">
        <span
          class="flex size-6 flex-none items-center justify-center rounded-full bg-muted text-xs font-medium"
          aria-hidden="true"
        >{{ index + 1 }}</span>
        <div class="flex min-w-0 flex-1 flex-col items-start gap-2 pt-0.5">
          <p class="m-0">{{ $t(`common.appGuide.${provider}.${step.key}`) }}</p>
          <Button
            v-if="step.open"
            as="a"
            variant="outline"
            size="sm"
            :href="step.open"
            target="_blank"
            rel="noopener noreferrer"
          >
            {{ $t('common.appGuide.openPage') }}
            <ArrowUpRight class="size-4" aria-hidden="true" />
          </Button>
          <template v-if="step.paste">
            <template v-if="origin">
              <div
                v-for="path in step.paste"
                :key="path"
                data-slot="paste-address"
                class="flex w-full items-center gap-2 rounded-lg border bg-muted/50 py-1 pr-1 pl-3"
              >
                <code class="min-w-0 flex-1 font-mono text-xs break-all select-all">{{ origin + path }}</code>
                <CopyLinkButton
                  class="my-0 flex-none"
                  :url="origin + path"
                  :label="$t('common.copyLink')"
                  code
                  icon-only
                />
              </div>
            </template>
            <InlineNotice v-else-if="wizard.isError.value" tone="error" compact>
              {{ $t('common.appGuide.addressFailed') }}
            </InlineNotice>
            <Skeleton v-else class="h-10 w-full" />
          </template>
        </div>
      </li>
    </ol>
  </div>
</template>

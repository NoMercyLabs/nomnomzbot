<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { useMutation, useQuery } from '@tanstack/vue-query';
import { computed, onMounted, watch } from 'vue';
import { useRouter } from 'vue-router';

import {
  deviceApprovalQuery,
  startDeviceSignIn,
  type DeviceCode,
  type DeviceOutcome,
  type LoginProvider,
} from '@/api/signIn';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';

import PublicWait from '../../components/PublicWait.vue';

const props = defineProps<{ provider: LoginProvider; returnTo: string }>();
const emit = defineEmits<{ cancel: [] }>();

const router = useRouter();
const start = useMutation({ mutationFn: () => startDeviceSignIn(props.provider.key) });
const code = computed<DeviceCode | null>(() => start.data.value ?? null);
const site = computed(() =>
  code.value
    ? new URL(code.value.verificationUri).host
    : '');

const approval = useQuery(computed(() => deviceApprovalQuery(props.provider.key, code.value)));

const outcome = computed<DeviceOutcome | 'failed' | null>(() => {
  if (start.isError.value || (start.isSuccess.value && !code.value))
    return 'failed';

  if (approval.isError.value)
    return 'error';

  const status: string | undefined = approval.data.value?.status;

  return status === 'authorized' ||
    status === 'expired' ||
    status === 'denied' ||
    status === 'error'
    ? status
    : null;
});

watch(outcome, async (now) => {
  if (now === 'authorized') {
    await router.replace(props.returnTo);
  }
});

onMounted(() => start.mutate());
</script>

<template>
  <div class="flex flex-col gap-3">
    <template v-if="outcome === null || outcome === 'authorized'">
      <PublicWait v-if="!code">{{ $t('site.login.device.starting') }}</PublicWait>
      <template v-else>
        <p class="text-sm">{{ $t('site.login.device.instruction', { site }) }}</p>
        <p
          class="rounded-md border border-border bg-muted py-3 text-center font-mono text-2xl font-semibold tracking-widest select-all"
          :aria-label="$t('site.login.device.codeLabel')"
        >
          {{ code.userCode }}
        </p>
        <Button as="a"
                :href="code.verificationUri"
                target="_blank"
                rel="noopener"
                class="w-full"
        >
          {{ $t('site.login.device.open', { site }) }}
        </Button>
        <CopyLinkButton class="w-full" :url="code.verificationUri" :label="$t('common.copyLink')" />
        <PublicWait>{{ $t('site.login.device.waiting') }}</PublicWait>
      </template>
    </template>
    <template v-else>
      <InlineNotice tone="error" compact>
        {{ $t(`site.login.device.${outcome}`, { provider: provider.displayName }) }}
      </InlineNotice>
      <Button variant="outline" class="w-full" @click="start.mutate()">{{
        $t('site.login.device.again')
      }}</Button>
    </template>
    <Button variant="ghost" class="w-full" @click="emit('cancel')">{{
      $t('site.login.device.back')
    }}</Button>
  </div>
</template>

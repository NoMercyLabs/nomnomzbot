<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The opt-in for chat extras that only Twitch's own web page API has. The token is the whole Twitch account,
// so the warning comes before the field. The bot never shows the token again; one button removes it.
import { computed, ref } from 'vue';

import {
  useRemoveWebToken,
  useSaveWebToken,
  type TwitchWebAccess,
} from '@/api/chatWebAccess';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';

const props = defineProps<{
  channelId: string;
  access: TwitchWebAccess;
}>();

const save = useSaveWebToken(() => props.channelId);
const remove = useRemoveWebToken(() => props.channelId);
const token = ref('');

const broken = computed(() =>
  props.access.capabilities.filter((capability) => capability.state === 'broken'));

function submit(): void {
  const value = token.value.trim();

  if (value === '') return;

  save.mutate(value, { onSuccess: clearToken });
}

function clearToken(): void {
  token.value = '';
}
</script>

<template>
  <section class="flex flex-col gap-3 border-t pt-6" data-test="web-access">
    <h3 class="text-sm font-medium">{{ $t('dashboard.chat.identity.web.title') }}</h3>
    <p class="text-sm text-muted-foreground text-pretty">
      {{ $t('dashboard.chat.identity.web.description') }}
    </p>

    <template v-if="access.hasToken">
      <p class="text-sm" data-test="web-saved">{{ $t('dashboard.chat.identity.web.saved') }}</p>
      <ul v-if="broken.length > 0" class="flex flex-col gap-1" data-test="web-broken">
        <li v-for="capability in broken" :key="capability.name">
          <InlineNotice tone="warning" compact>
            {{ $t(`dashboard.chat.identity.web.reason.${capability.reason ?? 'refused'}`, {
              feature: $t(`dashboard.chat.identity.web.capability.${capability.name}`),
            }) }}
          </InlineNotice>
        </li>
      </ul>
      <Button
        variant="outline"
        class="self-start"
        :loading="remove.isPending.value"
        data-test="web-remove"
        @click="remove.mutate()"
      >
        {{ $t('dashboard.chat.identity.web.remove') }}
      </Button>
    </template>

    <form v-else class="flex flex-col gap-3" @submit.prevent="submit">
      <InlineNotice tone="warning" data-test="web-warning">
        {{ $t('dashboard.chat.identity.web.warning') }}
      </InlineNotice>
      <Field>
        <FieldLabel for="twitch-web-token">{{ $t('dashboard.chat.identity.web.token') }}</FieldLabel>
        <Input
          id="twitch-web-token"
          v-model="token"
          type="password"
          autocomplete="off"
          spellcheck="false"
          data-test="web-token"
        />
      </Field>
      <p class="text-sm text-muted-foreground text-pretty">
        {{ $t('dashboard.chat.identity.web.howTo') }}
      </p>
      <Button
        type="submit"
        variant="outline"
        class="self-start"
        :loading="save.isPending.value"
        :disabled-reason="token.trim() === '' ? $t('common.off.fillIn') : undefined"
        data-test="web-save"
      >
        {{ $t('dashboard.chat.identity.web.save') }}
      </Button>
    </form>
    <InlineNotice
      v-if="save.isError.value || remove.isError.value"
      tone="error"
      compact
      :error="save.error.value ?? remove.error.value"
    >
      {{ $t('dashboard.chat.identity.web.failed') }}
    </InlineNotice>
  </section>
</template>

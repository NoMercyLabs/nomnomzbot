<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What a service needs before its sign-in page can open: Spotify its client ID and secret, Shopify its shop
// name. Connect and Reconnect both open it. A stored Spotify secret is never shown; left empty, it stays.
import { computed, ref, useId, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSaveSpotifyCredentials, useSpotifyCredentials } from '@/api/integrations';
import AppGuide from '@/components/layout/AppGuide.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText } from '@/lib/errors';

const props = defineProps<{
  provider: string;
  name: string;
  reconnect?: boolean;
}>();
const emit = defineEmits<{ ready: [shopDomain?: string] }>();
const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const credentials = useSpotifyCredentials(channelId);
const save = useSaveSpotifyCredentials(channelId);
const formId = useId();

const clientId = ref('');
const clientSecret = ref('');
const shopDomain = ref('');
const error = ref<string | undefined>(undefined);

const isSpotify = computed(() => props.provider === 'spotify');
const stored = computed(() => credentials.data.value ?? null);

// Nothing new typed over a complete app: there is nothing to save.
const unchanged = computed(() =>
  stored.value?.hasClientSecret === true &&
  clientId.value.trim() === stored.value.clientId &&
  clientSecret.value === '');

const complete = computed(() => {
  if (!isSpotify.value)
    return shopDomain.value.trim() !== '';

  return unchanged.value || (clientId.value.trim() !== '' && clientSecret.value !== '');
});

watch([open, () => stored.value?.clientId], () => {
  clientId.value = stored.value?.clientId ?? '';
  clientSecret.value = '';
  error.value = undefined;
}, { immediate: true });

async function submit(): Promise<void> {
  error.value = undefined;

  try {
    if (isSpotify.value && !unchanged.value) {
      await save.mutateAsync({
        clientId: clientId.value.trim(),
        clientSecret: clientSecret.value,
      });
    }

    open.value = false;

    emit('ready', isSpotify.value
      ? undefined
      : shopDomain.value.trim());
  } catch (failure) {
    error.value = errorText(failure, t);
  }
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    class="sm:max-w-xl"
    :title="reconnect
      ? $t('dashboard.settings.integrations.details.reconnectTitle', { name })
      : $t('dashboard.settings.integrations.details.title', { name })"
    :action="$t('dashboard.settings.integrations.details.continue', { name })"
    :pending="save.isPending.value"
    :disabled-reason="complete ? undefined : $t('common.off.fillIn')"
    :error="error"
    @submit="submit"
  >
    <template v-if="isSpotify">
      <AppGuide
        v-if="!credentials.isPending.value"
        provider="spotify"
        :saved="stored?.hasClientSecret === true"
      />
      <Field>
        <FieldLabel :for="`${formId}-id`">{{ $t('dashboard.settings.integrations.details.clientId') }}</FieldLabel>
        <Input
          :id="`${formId}-id`"
          v-model="clientId"
          name="clientId"
          autocomplete="off"
        />
      </Field>
      <Field>
        <FieldLabel :for="`${formId}-secret`">
          {{ $t('dashboard.settings.integrations.details.clientSecret') }}
        </FieldLabel>
        <Input
          :id="`${formId}-secret`"
          v-model="clientSecret"
          name="clientSecret"
          type="password"
          autocomplete="new-password"
          :placeholder="stored?.hasClientSecret
            ? $t('dashboard.settings.integrations.details.secretKept')
            : undefined"
        />
      </Field>
    </template>
    <Field v-else>
      <div class="flex items-center gap-1.5">
        <FieldLabel :for="`${formId}-shop`">
          {{ $t('dashboard.settings.integrations.details.shopDomain') }}
        </FieldLabel>
        <FieldInfo>{{ $t('dashboard.settings.integrations.details.shopDomainHelp') }}</FieldInfo>
      </div>
      <Input
        :id="`${formId}-shop`"
        v-model="shopDomain"
        name="shopDomain"
        autocomplete="off"
      />
    </Field>
  </FormDialog>
</template>

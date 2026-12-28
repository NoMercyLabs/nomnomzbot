<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Join with the code that the person of the other server passed on.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useJoinServer, type FederationServer } from '@/api/federationPeers';
import FormDialog from '@/components/layout/FormDialog.vue';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';

import { connectErrorText } from './serverWords';

const open = defineModel<boolean>('open', { required: true });
const emit = defineEmits<{ connected: [server: FederationServer] }>();

const { t } = useI18n();
const join = useJoinServer();
const code = ref('');

const failure = computed(() =>
  join.error.value === null
    ? undefined
    : connectErrorText(join.error.value, t));

watch(open, () => {
  code.value = '';
  join.reset();
});

function submit(): void {
  const typed = code.value.trim();

  join.mutate(typed, {
    onSuccess: ({ peer }) => {
      open.value = false;
      emit('connected', peer);
    },
  });
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-join-dialog
    class="sm:max-w-115"
    :title="$t('dashboard.settings.federation.servers.join.title')"
    :description="$t('dashboard.settings.federation.servers.join.description')"
    :action="$t('dashboard.settings.federation.servers.join.action')"
    :pending="join.isPending.value"
    :error="failure"
    @submit="submit"
  >
    <Field>
      <FieldLabel for="federation-join-code">
        {{ $t('dashboard.settings.federation.servers.join.code') }}
      </FieldLabel>
      <Input
        id="federation-join-code"
        v-model="code"
        required
        maxlength="20"
        class="font-mono uppercase"
        autocomplete="off"
        autocapitalize="characters"
        spellcheck="false"
      />
    </Field>
  </FormDialog>
</template>

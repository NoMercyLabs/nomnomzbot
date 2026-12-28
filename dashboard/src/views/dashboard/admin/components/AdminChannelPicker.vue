<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Picks one channel for the admin desk by name, a suspended one too. The tenants list needs its own key, so an
// admin without it (the billing role) searches with the key of the page the picker stands on.
import { useI18n } from 'vue-i18n';

import type { AdminChannelPage, AdminTenant } from '@/api/admin';
import PersonPicker from '@/components/layout/PersonPicker.vue';
import { usePlatformCan } from '@/composables/usePlatformCan';
import type { PersonChoice } from '@/lib/person';

import AdminChannelChoicePicker from './AdminChannelChoicePicker.vue';
import { useTenantSearch } from './tenantSearch';

defineProps<{
  page: AdminChannelPage;
  picked: PersonChoice | null;
  label?: string;
  inputId?: string;
}>();

const emit = defineEmits<{ pick: [channel: PersonChoice | null] }>();

const { t } = useI18n();
const { can } = usePlatformCan();

// The sign-in name tells two channels with one name apart; a channel that is not active says so.
function subLabel(login: string, status: string): string {
  return status === 'active'
    ? login
    : `${login}, ${t(`dashboard.admin.status.${status}`)}`;
}

const channelsOf = (tenant: AdminTenant): PersonChoice[] =>
  tenant.channels.map((channel) => ({
    platform: channel.provider,
    id: channel.broadcasterId,
    label: channel.name,
    subLabel: subLabel(tenant.login, channel.status),
  }));

const {
  search,
  state,
  people,
  error,
  retry,
} = useTenantSearch({ kind: 'streamer' }, channelsOf);
</script>

<template>
  <PersonPicker
    v-if="can('tenant:read')"
    v-model:search="search"
    subject="channel"
    :picked="picked"
    :people="people"
    :state="state"
    :error="error"
    :label="label"
    :input-id="inputId"
    @pick="emit('pick', $event)"
    @retry="retry"
  />
  <AdminChannelChoicePicker
    v-else
    :page="page"
    :picked="picked"
    :label="label"
    :input-id="inputId"
    @pick="emit('pick', $event)"
  />
</template>

<!--
  -----------------------------------------------------------------------------
   Copyright (c) NoMercy Labs.

   This file is part of NomNomzBot. You may use, change and share it for free,
   for any noncommercial purpose, under the PolyForm Noncommercial License
   1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
   See LICENSE for details, and TRADEMARKS.md for the name and logo.

   SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
  -----------------------------------------------------------------------------
-->
<script setup lang="ts">
// The one Act as dialog: the reason, how long, and the person (the channel owner first). One confirm opens the
// support session for the channel and acts as the person in it. Opened without a channel, it asks for one first.
// The parent mounts it only while it is open.
import { refDebounced } from '@vueuse/core';
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useAdminTenants, type AdminTenant, type AdminTenantsParams } from '@/api/admin';
import { useTenantMembers, type TenantMember } from '@/api/adminTenants';
import FormDialog from '@/components/layout/FormDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { Field, FieldLabel, FieldTitle } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useActAs } from '@/composables/useActAs';
import { errorText } from '@/lib/errors';
import { byText } from '@/lib/order';

export type ActAsChannel = { id: string; name: string };

type StreamerRow = AdminTenant & { channel: NonNullable<AdminTenant['channel']> };

function hasChannel(row: AdminTenant): row is StreamerRow {
  // The server leaves a null field out of the JSON, so a viewer row has no channel key at all.
  return Boolean(row.channel);
}

type Length = '30' | '60' | '120' | '240';

const props = defineProps<{ channel: ActAsChannel | null }>();
const emit = defineEmits<{ close: [] }>();

const { t } = useI18n();
const actAs = useActAs();

const lengths = ['30', '60', '120', '240'] as const satisfies readonly Length[];

const reason = ref('');
const length = ref<Length>('60');
const picked = ref<ActAsChannel | null>(props.channel);
const channelSearch = ref('');
const personSearch = ref('');
const person = ref<TenantMember | null>(null);
const failure = ref('');

const channelTyped = refDebounced(channelSearch, 300);
const personTyped = refDebounced(personSearch, 300);

const channelParams = computed<AdminTenantsParams>(() => ({
  search: channelTyped.value.trim(),
  kind: 'streamer',
  page: 1,
  take: 50,
}));

const tenants = useAdminTenants(channelParams);

// Only a streamer has a channel to act in; the list asks for streamers, and a row without a channel is skipped.
const channelOptions = computed<StreamerRow[]>(() =>
  (tenants.data.value?.data ?? [])
    .filter(hasChannel)
    .sort(byText((row) =>
      row.channel.name)));
const channelId = computed<string | null>(() => picked.value?.id ?? null);
const members = useTenantMembers(channelId, personTyped);
const people = computed<TenantMember[]>(() =>
  [...(members.data.value?.data ?? [])].sort(byText((row) =>
    row.displayName)));

const lengthOptions = computed(() =>
  lengths.map((value) => ({ value, label: t(`dashboard.admin.actAs.lengths.${value}`) })));

// The chosen person stays chosen while a search shows other people.
const personId = computed<string>({
  get: () => person.value?.userId ?? '',
  set: (id: string) => {
    person.value = people.value.find((row) => row.userId === id) ?? person.value;
  },
});

const title = computed<string>(() =>
  picked.value === null
    ? t('dashboard.admin.actAs.titleAny')
    : t('dashboard.admin.actAs.title', { channel: picked.value.name }));

const ready = computed<boolean>(
  () => channelId.value !== null && personId.value !== '' && reason.value.trim() !== '',
);
const notReady = computed<string | undefined>(() => {
  if (ready.value)
    return undefined;

  return channelId.value === null || personId.value === ''
    ? t('common.off.pick')
    : t('common.off.fillIn');
});

// The owner is the person to act as unless the admin picks another. The members may already be cached.
watch(
  people,
  (rows: TenantMember[]) => {
    if (person.value !== null) return;

    person.value = rows.find((row) => row.relation === 'owner') ?? rows[0] ?? null;
  },
  { immediate: true },
);

function pickChannel({ channel }: StreamerRow): void {
  picked.value = { id: channel.broadcasterId, name: channel.name };
  person.value = null;
}

function relationLabel(row: TenantMember): string {
  return t(`dashboard.admin.actAs.relation.${row.relation}`);
}

async function submit(): Promise<void> {
  if (!ready.value) return;

  failure.value = '';

  try {
    await actAs.start({
      broadcasterId: channelId.value!,
      userId: personId.value,
      justification: reason.value.trim(),
      minutes: Number(length.value),
    });

    emit('close');
  } catch (error) {
    failure.value = errorText(error, t);
  }
}
</script>

<template>
  <FormDialog
    :open="true"
    :title="title"
    :description="t('dashboard.admin.actAs.description')"
    :action="t('dashboard.admin.actAs.action')"
    :pending="actAs.pending.value"
    :disabled-reason="notReady"
    :error="failure || undefined"
    @update:open="emit('close')"
    @submit="submit"
  >
    <Field v-if="channel === null">
      <FieldLabel for="act-as-channel">{{ t('dashboard.admin.actAs.channel') }}</FieldLabel>
      <Input
        id="act-as-channel"
        v-model="channelSearch"
        data-act-as-channel-search
        autocomplete="off"
        :placeholder="t('dashboard.admin.actAs.channelSearch')"
      />
      <ul
        v-if="channelOptions.length > 0"
        class="max-h-40 overflow-auto rounded-lg border border-border p-1"
      >
        <li v-for="row in channelOptions" :key="row.channel.broadcasterId">
          <button
            type="button"
            data-act-as-channel-option
            :aria-pressed="row.channel.broadcasterId === channelId"
            class="flex min-h-9 w-full items-center rounded-md px-2 text-left text-sm -outline-offset-2! hover:bg-accent aria-pressed:bg-accent aria-pressed:font-medium"
            @click="pickChannel(row)"
          >
            {{ row.channel.name }}
          </button>
        </li>
      </ul>
      <InlineNotice
        v-else-if="tenants.isError.value"
        data-act-as-channels-failed
        tone="error"
        compact
        :on-retry="() => tenants.refetch()"
      >
        {{ errorText(tenants.error.value, t) }}
      </InlineNotice>
      <p v-else role="status" class="text-sm text-muted-foreground">
        {{
          tenants.isPending.value
            ? t('dashboard.admin.actAs.channelsLoading')
            : t('dashboard.admin.actAs.channelsNone')
        }}
      </p>
    </Field>
    <Field>
      <FieldLabel for="act-as-reason">{{ t('dashboard.admin.actAs.reason') }}</FieldLabel>
      <Input
        id="act-as-reason"
        v-model="reason"
        data-act-as-reason
        required
        :placeholder="t('dashboard.admin.actAs.reasonHint')"
      />
    </Field>
    <Field>
      <FieldTitle>{{ t('dashboard.admin.actAs.length') }}</FieldTitle>
      <SegmentedControl
        v-model="length"
        :label="t('dashboard.admin.actAs.length')"
        :options="lengthOptions"
      />
    </Field>
    <Field v-if="channelId !== null">
      <FieldLabel for="act-as-person">{{ t('dashboard.admin.actAs.person') }}</FieldLabel>
      <Input
        v-model="personSearch"
        data-act-as-person-search
        autocomplete="off"
        :aria-label="t('dashboard.admin.actAs.personSearch')"
        :placeholder="t('dashboard.admin.actAs.personSearch')"
      />
      <Select v-model="personId">
        <SelectTrigger id="act-as-person" data-act-as-person class="w-full">
          <SelectValue :placeholder="t('dashboard.admin.actAs.pickPerson')">
            {{ person?.displayName }}
          </SelectValue>
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="row in people" :key="row.userId" :value="row.userId">
            {{ row.displayName }}
            <span class="text-muted-foreground">{{ relationLabel(row) }}</span>
          </SelectItem>
        </SelectContent>
      </Select>
      <InlineNotice
        v-if="members.isError.value"
        tone="error"
        compact
        :on-retry="() => members.refetch()"
      >
        {{ errorText(members.error.value, t) }}
      </InlineNotice>
      <p v-else-if="people.length === 0" role="status" class="text-sm text-muted-foreground">
        {{
          members.isPending.value
            ? t('dashboard.admin.actAs.peopleLoading')
            : t('dashboard.admin.actAs.peopleNone')
        }}
      </p>
    </Field>
  </FormDialog>
</template>

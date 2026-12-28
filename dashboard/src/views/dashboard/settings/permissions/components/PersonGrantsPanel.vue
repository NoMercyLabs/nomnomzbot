<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Dangerous capabilities are given to one person, never to a whole role. Only the actions the bot allows
// as a personal grant are offered.
import Add from '~icons/nnz/add';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ViewerOption } from '@/api/community';
import {
  useActionMatrix,
  useGrantCapability,
  usePersonGrants,
  namedGrantSlug,
  useRevokeCapability,
} from '@/api/permissions';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import DateTime from '@/components/layout/DateTime.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { compareText } from '@/lib/order';
import RowEditDelete from '@/components/layout/RowEditDelete.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import ViewerPicker from '@/components/layout/ViewerPicker.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';
import { fromLocalInput } from '@/lib/time';

import { areaOf, useActionAbout, useActionName, useAreaLabel } from '../actionArea';
import { capabilityGrants } from '../personGrant';
import OptionSelect, { type Option } from './OptionSelect.vue';

defineProps<{ canManage: boolean }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const grants = usePersonGrants(channelId);
const matrix = useActionMatrix(channelId);
const grant = useGrantCapability(channelId);
const revoke = useRevokeCapability(channelId);
const state = usePanelState(grants);
const matrixState = usePanelState(matrix);

const picked = ref<ViewerOption | null>(null);
const capability = ref<string | undefined>(undefined);
const error = ref<string | undefined>(undefined);
// The end in the viewer's local time, as the field holds it; empty means the grant never ends.
const ends = ref('');
const endPassed = computed(() => ends.value !== '' && Date.parse(ends.value) <= Date.now());

const knownText = (key: string, part: string): string =>
  t(`dashboard.settings.permissions.grants.known.${namedGrantSlug(key)}.${part}`);

const actionName = useActionName();
const descriptionOf = (key: string): string | null | undefined =>
  matrix.data.value?.find((row) => row.actionKey === key)?.description;

// A sensitive grant shows its own name; any other the plain name of its action, never the key.
const nameOf = (key: string): string =>
  namedGrantSlug(key) === undefined
    ? actionName({ actionKey: key, description: descriptionOf(key) })
    : knownText(key, 'name');

// What the capability allows, left out when the name already says exactly that.
const actionAbout = useActionAbout();

const aboutOf = (key: string): string | undefined => {
  const about = actionAbout({ actionKey: key, description: descriptionOf(key) });

  if (about === nameOf(key))
    return undefined;

  return about;
};

const sort = useListSortControl<'name' | 'capability'>('person-grants', () => [
  { value: 'name', label: t('listSort.keys.name') },
  { value: 'capability', label: t('listSort.keys.capability') },
]);

// The grants in the open order: by person, or by the capability they carry.
const rows = computed(() =>
  sort.sorted(capabilityGrants(grants.data.value ?? []), (row, key) =>
    key === 'name'
      ? (row.username ?? row.userId)
      : nameOf(row.capabilityActionKey)),
);

// The capabilities read by type: one section per area, the sections and the names inside them in name order.
const areaLabel = useAreaLabel();
const options = computed<Option[]>(() =>
  (matrix.data.value ?? [])
    .filter((row) => row.isGrantableViaPermit)
    .map((row) => ({
      value: row.actionKey,
      label: nameOf(row.actionKey),
      group: areaLabel(areaOf(row.actionKey)),
    }))
    .sort((left, right) =>
      compareText(left.group, right.group) || compareText(left.label, right.label)),
);

// The picked capability, when it is one that carries a consequence text.
const picking = computed(() => {
  const key = capability.value;

  return key !== undefined && namedGrantSlug(key) !== undefined
    ? key
    : undefined;
});

// Under the picker: a known consequence first, else the sentence that says what the capability allows.
const hint = computed<string | undefined>(() => {
  if (picking.value !== undefined)
    return knownText(picking.value, 'detail');

  return capability.value === undefined
    ? undefined
    : aboutOf(capability.value);
});

const confirming = ref(false);

const consequences = computed<string[]>(() =>
  picking.value === undefined
    ? []
    : [knownText(picking.value, 'can'), knownText(picking.value, 'cannot')],
);

const confirmTitle = computed<string>(() =>
  picking.value === undefined || picked.value === null
    ? ''
    : t('dashboard.settings.permissions.grants.confirmTitle', {
        name: picked.value.label,
        capability: nameOf(picking.value),
      }),
);

const revokeOpen = ref(false);
const revoking = ref({
  userId: '',
  actionKey: '',
  name: '',
  capability: '',
});

function askRevoke(userId: string, actionKey: string, name: string): void {
  revoking.value = {
    userId,
    actionKey,
    name,
    capability: nameOf(actionKey),
  };

  revokeOpen.value = true;
}

// A refused revoke leaves the question open with the reason on it.
function confirmRevoke(): void {
  const { userId, actionKey } = revoking.value;

  revoke.mutate({ userId, actionKey }, {
    onSuccess: () => {
      revokeOpen.value = false;
    },
  });
}

// The person, the capability and the end stay in the form when the bot refuses, so it can be tried again.
async function give(): Promise<void> {
  if (picked.value === null || capability.value === undefined) return;

  const expiresAt = ends.value === ''
    ? undefined
    : fromLocalInput(ends.value);
  const given = {
    person: picked.value,
    actionKey: capability.value,
    expiresAt,
  };

  error.value = undefined;

  try {
    await grant.mutateAsync(given);
    picked.value = null;
    ends.value = '';
  } catch (failure) {
    error.value = errorText(failure, t);
  }

  confirming.value = false;
}

// A grant with a known consequence is confirmed first; the rest are given straight away.
async function add(): Promise<void> {
  if (picking.value === undefined)
    return give();

  confirming.value = true;
}
</script>

<template>
  <PanelCard
    data-panel="person-grants"
    pad
    :title="$t('dashboard.settings.permissions.grants.title')"
    :description="$t('dashboard.settings.permissions.grants.description')"
    :state="state"
    :error-text="$t('dashboard.settings.permissions.grants.loadFailed')"
    :error="grants.error.value"
    @retry="grants.refetch()"
  >
    <template #actions>
      <ListSort v-bind="sort.control.value" :row-count="rows.length" />
    </template>
    <p v-if="rows.length === 0" class="pb-3 text-sm text-muted-foreground">
      {{ $t("dashboard.settings.permissions.grants.empty") }}
    </p>
    <RowGroup>
      <SummaryRow
        v-for="row in rows"
        :key="row.id"
        :data-grant="`${row.userId}:${row.capabilityActionKey}`"
        :title="row.username ?? row.userId"
        :detail="nameOf(row.capabilityActionKey)"
        :meta="aboutOf(row.capabilityActionKey)"
      >
        <template v-if="row.expiresAt" #meta>
          <span v-if="aboutOf(row.capabilityActionKey)" class="block">
            {{ aboutOf(row.capabilityActionKey) }}
          </span>
          <i18n-t
            keypath="dashboard.settings.permissions.grants.endsAt"
            tag="span"
            class="block"
            scope="global"
          >
            <template #when><DateTime :value="row.expiresAt" /></template>
          </i18n-t>
        </template>
        <template #end>
          <RowEditDelete
            v-if="canManage"
            data-grant-revoke
            :editable="false"
            edit-label=""
            :delete-label="
              $t('dashboard.settings.permissions.grants.revoke', {
                name: row.username ?? row.userId,
              })
            "
            @delete="
              askRevoke(row.userId, row.capabilityActionKey, row.username ?? row.userId)
            "
          />
        </template>
      </SummaryRow>
    </RowGroup>
    <div
      v-if="canManage"
      class="flex flex-wrap items-center gap-2 pt-3 max-md:flex-col max-md:items-stretch max-md:*:w-full"
    >
      <ViewerPicker
        in-row
        :picked="picked"
        :label="$t('dashboard.settings.permissions.grants.person')"
        @pick="picked = $event"
      />
      <OptionSelect
        v-model="capability"
        data-new-capability
        :label="$t('dashboard.settings.permissions.grants.capability')"
        :placeholder="
          matrixState === 'loading'
            ? $t('dashboard.settings.permissions.grants.capabilityLoading')
            : $t('dashboard.settings.permissions.grants.capability')
        "
        :options="options"
        :disabled="matrixState !== 'ready'"
      />
      <label
        class="flex items-center gap-2 text-sm whitespace-nowrap text-muted-foreground max-md:flex-col max-md:items-start"
      >
        {{ $t("dashboard.settings.permissions.grants.ends") }}
        <Input v-model="ends" type="datetime-local" data-grant-end class="w-auto max-md:w-full" />
      </label>
      <Button
        variant="outline"
        data-grant-add
        :disabled="
          picked === null || capability === undefined || endPassed
        "
        :loading="grant.isPending.value"
        @click="add"
      >
        <Add class="size-5" />
        {{ $t("dashboard.settings.permissions.grants.add") }}
      </Button>
    </div>
    <p v-if="hint && canManage" data-grant-hint class="pt-3 text-sm text-balance text-muted-foreground">
      {{ hint }}
    </p>
    <InlineNotice
      v-if="matrixState === 'error' && canManage"
      data-capability-failed
      tone="error"
      :error="matrix.error.value"
      compact
      class="pt-3"
      :on-retry="() => void matrix.refetch()"
    >
      {{ $t("dashboard.settings.permissions.grants.capabilityFailed") }}
    </InlineNotice>
    <InlineNotice v-if="endPassed && canManage" tone="error" compact class="pt-3">
      {{ $t("dashboard.settings.permissions.grants.endPassed") }}
    </InlineNotice>
    <InlineNotice v-if="error" tone="error" compact class="pt-3">{{ error }}</InlineNotice>
  </PanelCard>
  <ConfirmDialog
    v-model:open="confirming"
    :title="confirmTitle"
    :description="picking === undefined ? undefined : knownText(picking, 'detail')"
    :consequences="consequences"
    :action="$t('dashboard.settings.permissions.grants.confirm')"
    :pending="grant.isPending.value"
    @confirm="give"
  />
  <ConfirmDialog
    v-model:open="revokeOpen"
    :title="$t('dashboard.settings.permissions.grants.askTitle', {
      name: revoking.name,
      capability: revoking.capability,
    })"
    :description="$t('dashboard.settings.permissions.grants.askEffect', { name: revoking.name })"
    :action="$t('dashboard.settings.permissions.grants.askAction')"
    :pending="revoke.isPending.value"
    @confirm="confirmRevoke"
  />
</template>

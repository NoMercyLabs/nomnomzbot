<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The team: who manages the channel and with which role. Roles are named, never numbered.
import Add from '~icons/nnz/add';
import Trash from '~icons/nnz/trash';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ViewerOption } from '@/api/community';
import {
  teamRoleOf,
  teamRoles,
  useAddMember,
  useMembers,
  useRemoveMember,
  useSetMemberRole,
  type Membership,
  type TeamRole,
} from '@/api/permissions';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import PlatformMark from '@/components/layout/PlatformMark.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import ViewerPicker from '@/components/layout/ViewerPicker.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useProviderName } from '@/composables/useProviderName';
import { errorText } from '@/lib/errors';

import OptionSelect, { type Option } from './OptionSelect.vue';

defineProps<{ canManage: boolean }>();

const { t } = useI18n();
const platformName = useProviderName();
const { channelId } = useCurrentChannel();
const members = useMembers(channelId);
const setRole = useSetMemberRole(channelId);
const addMember = useAddMember(channelId);
const remove = useRemoveMember(channelId);
const state = usePanelState(members);

const rows = computed(() => members.data.value ?? []);
const picked = ref<ViewerOption | null>(null);
const newRole = ref<TeamRole>('Moderator');
const error = ref<string | undefined>(undefined);

const roleLabel = (role: string): string => t(`dashboard.settings.permissions.role.${role}`);

// The logo is not in a control's label, and two people can share a name: a screen reader hears the platform too.
const spokenName = (member: Membership): string =>
  `${member.username ?? member.userId} (${platformName(member.platform)})`;

const grantable = teamRoles.filter((role) => role !== 'Broadcaster');
const toOption = (role: TeamRole): Option => ({ value: role, label: roleLabel(role) });
const addOptions = computed<Option[]>(() => grantable.map(toOption));

const rowOptions = computed<Option[]>(() =>
  teamRoles.map((role) => ({
    value: role,
    label: roleLabel(role),
    disabled: role === 'Broadcaster',
  })));

// Two rows with one name: the question about one of them says the platform too.
function askedName(member: Membership): string {
  const name = member.username ?? member.userId;
  const isShared = rows.value.some((other) =>
    other.id !== member.id &&
    other.username?.toLowerCase() === name.toLowerCase());

  return isShared
    ? spokenName(member)
    : name;
}

const removeOpen = ref(false);
const removing = ref({
  userId: '',
  name: '',
  role: '',
});

function askRemove(member: Membership): void {
  removing.value = {
    userId: member.userId,
    name: askedName(member),
    role: roleLabel(teamRoleOf(member.role)),
  };

  removeOpen.value = true;
}

// A refused removal leaves the question open with the reason on it.
function confirmRemove(): void {
  remove.mutate(removing.value.userId, {
    onSuccess: () => {
      removeOpen.value = false;
    },
  });
}

// True when the bot took the change.
async function run(action: Promise<void>): Promise<boolean> {
  error.value = undefined;

  try {
    await action;

    return true;
  } catch (failure) {
    error.value = errorText(failure, t);

    return false;
  }
}

const changeRole = (userId: string, role: TeamRole): Promise<boolean> =>
  run(setRole.mutateAsync({ userId, role }));

// The picked person stays in the form when the bot refuses, so the add can be tried again.
async function add(): Promise<void> {
  if (picked.value === null) return;

  const added = await run(addMember.mutateAsync({ person: picked.value, role: newRole.value }));

  if (added) {
    picked.value = null;
  }
}
</script>

<template>
  <PanelCard
    data-panel="team-roles"
    tier="lead"
    :title="$t('dashboard.settings.permissions.team.title')"
    :description="$t('dashboard.settings.permissions.team.description')"
    :state="state"
    :error-text="$t('dashboard.settings.permissions.team.loadFailed')"
    :error="members.error.value"
    @retry="members.refetch()"
  >
    <RowGroup>
      <SummaryRow
        v-for="member in rows"
        stack
        truncate
        :key="member.id"
        :data-member="member.username ?? member.userId"
        :title="member.username ?? member.userId"
      >
        <template #title>
          <span class="flex min-w-0 items-center gap-1.5">
            <span class="truncate">{{ member.username ?? member.userId }}</span>
            <PlatformMark :platform="member.platform" />
          </span>
        </template>
        <template #trailing>
          <OptionSelect
            data-member-role
            :label="$t('dashboard.settings.permissions.team.roleOf', { name: spokenName(member) })"
            :model-value="teamRoleOf(member.role)"
            :options="rowOptions"
            :disabled="!canManage || member.isOwner"
            @update:model-value="changeRole(member.userId, $event as TeamRole)"
          />
          <Button
            v-if="canManage"
            variant="ghost"
            size="icon"
            data-member-remove
            :disabled-reason="member.isOwner ? $t('common.off.ownerRole') : undefined"
            :aria-label="$t('dashboard.settings.permissions.team.remove', { name: spokenName(member) })"
            @click="askRemove(member)"
          >
            <Trash class="size-5" />
          </Button>
        </template>
      </SummaryRow>
    </RowGroup>
    <div
      v-if="canManage"
      class="flex flex-wrap items-center gap-2 px-2 pt-3 max-md:flex-col max-md:items-stretch max-md:*:w-full"
    >
      <ViewerPicker
        in-row
        :picked="picked"
        :label="$t('dashboard.settings.permissions.team.person')"
        @pick="picked = $event"
      />
      <OptionSelect
        v-model="newRole"
        data-new-role
        :label="$t('dashboard.settings.permissions.team.newRole')"
        :options="addOptions"
      />
      <Button
          data-member-add
          :loading="addMember.isPending.value"
          :disabled-reason="picked === null ? $t('common.off.pick') : undefined"
          @click="add"
        >
        <Add class="size-5" />
        {{ $t('dashboard.settings.permissions.team.add') }}
      </Button>
    </div>
    <InlineNotice v-if="error" tone="error" compact class="pt-3">{{ error }}</InlineNotice>
  </PanelCard>
  <ConfirmDialog
    v-model:open="removeOpen"
    :title="$t('dashboard.settings.permissions.team.askTitle', { name: removing.name })"
    :description="$t('dashboard.settings.permissions.team.askEffect', {
      name: removing.name,
      role: removing.role,
    })"
    :action="$t('dashboard.settings.permissions.team.askAction')"
    :pending="remove.isPending.value"
    @confirm="confirmRemove"
  />
</template>

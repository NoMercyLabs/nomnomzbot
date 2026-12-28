<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The "currently live" role: one Discord role the bot puts on one member while the stream is live.
// While the role is applied the server refuses a change of role or member, so those fields lock.
// A change made elsewhere never overwrites a field the person changed here.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  liveRoleDefaultEnabled,
  useDeleteDiscordLiveRole,
  useDiscordLiveRole,
  useNotifyRoles,
  useSaveDiscordLiveRole,
  type DiscordConnection,
  type DiscordRole,
} from '@/api/discord';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { errorText } from '@/lib/errors';

import PickerError from './PickerError.vue';

const props = defineProps<{
  connection: DiscordConnection;
  guildRoles: DiscordRole[];
  pickerError: Error | null;
}>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();

const connectionId = (): string => props.connection.id;
const liveQuery = useDiscordLiveRole(channelId, connectionId);
const stored = computed(() => liveQuery.data.value ?? null);
const save = useSaveDiscordLiveRole(channelId, connectionId, () =>
  stored.value !== null);
const remove = useDeleteDiscordLiveRole(channelId, connectionId);

// A role viewers already pick for pings is not also the role worn while live, so it is left out of this list.
const notifyRoles = useNotifyRoles(channelId, connectionId);
const pickableRoles = computed<DiscordRole[]>(() =>
  props.guildRoles.filter((guildRole) =>
    !(notifyRoles.data.value ?? []).some((picked) => picked.discordRoleId === guildRole.id)));

type LiveRoleForm = {
  roleId: string;
  enabled: boolean;
};

// No form until the stored rule is read, so an unread rule never shows as "no role".
function savedForm(): LiveRoleForm | null {
  const rule = liveQuery.data.value;

  if (rule === undefined)
    return null;

  return {
    roleId: rule?.roleId ?? '',
    enabled: rule?.enabled ?? liveRoleDefaultEnabled,
  };
}

const writable = computed<boolean>(() => can('discord:config:write'));
const applied = computed<boolean>(() => stored.value?.isCurrentlyApplied ?? false);
const failure = computed<Error | null>(() => save.error.value ?? remove.error.value);
const busy = computed<boolean>(() => save.isPending.value || remove.isPending.value);
// The role goes to the streamer's own Discord account, which the server knows from the install.
// A refusal stays in the mutation error, which the panel shows.
const {
  draft,
  dirty,
  submit,
  discard,
} = useSettingsDraft<LiveRoleForm | null>({
  saved: savedForm,
  writable: () => writable.value,
  canSend: (form) => form.roleId !== '' && !busy.value,
  send: async (form) => {
    await save.mutateAsync(form);
  },
  refused: () => undefined,
});

// Why the last change of the role on Discord failed; the server clears it once a change works.
const changeFailedReason = computed<string | null>(() => {
  switch (stored.value?.lastErrorCode ?? '') {
    case '':
      return null;
    case 'DISCORD_MISSING_MANAGE_ROLES':
      return t('dashboard.discord.liveRole.failedManageRoles');
    case 'DISCORD_ROLE_HIERARCHY':
      return t('dashboard.discord.liveRole.failedHierarchy');
    default:
      return t('dashboard.discord.liveRole.failedOther');
  }
});

// The role is still on the streamer only when taking it back is what failed.
const changeFailedTitle = computed<string>(() =>
  applied.value
    ? t('dashboard.discord.liveRole.takeFailed')
    : t('dashboard.discord.liveRole.giveFailed'));

function removeRule(): void {
  remove.mutate();
}
</script>

<template>
  <form
    v-if="draft"
    id="live-role-form"
    class="flex flex-col gap-4"
    data-live-role-panel
    @submit.prevent="submit"
  >
    <StatusBadge v-if="applied" tone="ok" :label="t('dashboard.discord.liveRole.applied')" data-live-applied />

    <InlineNotice v-if="changeFailedReason" tone="error" :title="changeFailedTitle" data-live-change-failed>
      {{ changeFailedReason }}
    </InlineNotice>

    <Field>
      <FieldLabel>{{ t('dashboard.discord.liveRole.role') }}</FieldLabel>
      <Select v-model="draft.roleId" :disabled="!writable || applied">
        <SelectTrigger data-field="live-role" class="w-full">
          <SelectValue :placeholder="t('dashboard.discord.roles.discordRolePlaceholder')" />
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="guildRole in pickableRoles" :key="guildRole.id" :value="guildRole.id">
            {{ t('dashboard.discord.editor.roleOption', { name: guildRole.name }) }}
          </SelectItem>
        </SelectContent>
      </Select>
      <PickerError :error="pickerError" />
    </Field>

    <p data-live-owner class="text-sm text-muted-foreground">
      {{ t('dashboard.discord.liveRole.owner') }}
    </p>

    <RowGroup>
      <SettingRow
        v-model="draft.enabled"
        waits
        data-field="live-enabled"
        :title="t('dashboard.discord.liveRole.enabled')"
        :description="applied ? t('dashboard.discord.liveRole.appliedHelp') : t('dashboard.discord.liveRole.enabledHelp')"
        :disabled="!writable"
      />
    </RowGroup>

    <InlineNotice v-if="failure" tone="error" compact data-live-error>
      {{ errorText(failure, t) }}
    </InlineNotice>

    <EditorFooter
      v-if="writable"
      form="live-role-form"
      :dirty="dirty"
      :save-reason="draft.roleId === '' ? $t('common.off.pick') : undefined"
      :saving="save.isPending.value"
      @discard="discard"
    >
      <template #extra>
        <Button
          v-if="stored !== null && !applied"
          type="button"
          variant="ghost"
          size="sm"
          :loading="remove.isPending.value"
          :disabled="busy"
          data-remove-live-role
          @click="removeRule"
        >
          {{ t('dashboard.discord.liveRole.remove') }}
        </Button>
      </template>
    </EditorFooter>
  </form>
</template>

<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { useQueryClient } from '@tanstack/vue-query';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useChannelAccess } from '@/api/access';
import { actionRequiredKey } from '@/api/actionRequired';
import {
  useChatSettings,
  useClearChat,
  useMassBanRaiders,
  useOwnNameSpamRemoval,
  useRaidAssessments,
  useSetChatSettings,
  useSetOwnNameSpamRemoval,
  type ChatSettings,
} from '@/api/modTools';
import { useOwnNameSpamEverywhere } from '@/api/ownNameSpamEverywhere';
import { useShieldMode } from '@/api/shield';
import { channelIdWhen } from '@/composables/useCan';
import LockdownSection from './LockdownSection.vue';
import MassBanChannelsSection from './MassBanChannelsSection.vue';
import MassBanListsSection from './MassBanListsSection.vue';
import ProtectionStatusSection from './ProtectionStatusSection.vue';
import SpamEverywhereSwitch from '@/components/spam/SpamEverywhereSwitch.vue';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LoadingLine from '@/components/layout/LoadingLine.vue';
import OwnPermissionNotice from '@/components/layout/OwnPermissionNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Button } from '@/components/ui/button';
import NumberInput from '@/components/layout/NumberInput.vue';
import { Field, FieldLabel } from '@/components/ui/field';
import { Switch } from '@/components/ui/switch';
import { errorText, ownPermissionOf } from '@/lib/errors';

const props = defineProps<{ channelId: string | null; channelName: string }>();

const access = useChannelAccess(() => props.channelId);
const canRead = computed(() => access.can('moderation:chat:settings:read'));
const canWrite = computed(() => access.can('moderation:chat:settings:write'));
const canReadRaids = computed(() => access.can('moderation:queue:read'));
const canBan = computed(() => access.can('moderation:ban'));
const canMassBan = computed(() => access.can('moderation:massban'));
const canClear = computed(() => access.can('moderation:delete_message'));
const canProtection = computed(() => access.can('moderation:read'));
const settings = useChatSettings(() =>
  canRead.value
    ? props.channelId
    : null);
const save = useSetChatSettings(() => props.channelId);
const raids = useRaidAssessments(() =>
  canReadRaids.value
    ? props.channelId
    : null);
const ban = useMassBanRaiders(() => props.channelId);
const clear = useClearChat(() => props.channelId);
const queries = useQueryClient();
const ownRemoval = useOwnNameSpamRemoval(() =>
  canBan.value
    ? props.channelId
    : null);
const saveOwnRemoval = useSetOwnNameSpamRemoval(() => props.channelId);
const everywhere = useOwnNameSpamEverywhere();
const everywhereOn = computed(() => everywhere.data.value?.enabled === true);
const shield = useShieldMode(channelIdWhen(access, () =>
  props.channelId, 'moderation:shieldmode:read'));
const shieldPermission = computed(() =>
  ownPermissionOf(shield.error.value));

// The plain switches first, then the ones that carry a number.
const modeKeys = [
  'emotesOnly', 'subscriberOnly', 'uniqueChatMode',
  'slowMode', 'followersOnly', 'nonModeratorChatDelay',
] as const satisfies (keyof ChatSettings)[];

type Mode = (typeof modeKeys)[number];
const lengths = [
  {
    mode: 'slowMode',
    field: 'slowModeDelay',
    value: 30,
  },
  {
    mode: 'followersOnly',
    field: 'followersOnlyDuration',
    value: 10,
  },
  {
    mode: 'nonModeratorChatDelay',
    field: 'nonModeratorChatDelayDuration',
    value: 2,
  },
] as const satisfies {
  mode: Mode;
  field: keyof ChatSettings;
  value: number;
}[];

const hostile = computed(() => raids.data.value?.filter((raid) =>
  raid.verdict === 'hostile' && raid.isNetworkBlocked && !raid.isBanned) ?? []);
const targets = computed(() => [...new Set(hostile.value.map((raid) => raid.raiderTwitchUserId))]);
const banDisabled = computed(() =>
  targets.value.length === 0 ||
  raids.isPending.value ||
  raids.isError.value ||
  ban.isPending.value);

type DurationMode = (typeof lengths)[number]['mode'];

// The length a mode's hint names: its own setting field from `lengths`, or the chat delay for a mode without one.
function lengthOf(mode: Mode, current: ChatSettings): ChatSettings[(typeof lengths)[number]['field']] {
  const field = lengths.find((item) => item.mode === mode)?.field ?? 'nonModeratorChatDelayDuration';

  return current[field];
}

const rangeError = ref<DurationMode | null>(null);

function inRange(mode: DurationMode, value: number): boolean {
  if (mode === 'slowMode')
    return value >= 3 && value <= 120;

  if (mode === 'followersOnly')
    return value >= 0 && value <= 129600;

  return [2, 4, 6].includes(value);
}

const dialog = ref<'ban' | 'clear' | null>(null);
// The number of different accounts the open confirm showed; the server refuses a list that no longer has it.
const shownCount = ref(0);

function openBanConfirm(): void {
  shownCount.value = targets.value.length;
  dialog.value = 'ban';
}

const { t } = useI18n();
const failure = ref('');

function toggle(mode: Mode, value: boolean): void {
  if (!canWrite.value || !settings.data.value) return;

  const next = { ...settings.data.value, [mode]: value };
  const length = lengths.find((item) => item.mode === mode);

  if (length && value && Number(next[length.field]) < (mode === 'followersOnly'
    ? 0
    : 1)) {
    next[length.field] = length.value;
  }

  void saveSettings(next);
}

// A refused save rolls the cache back to the saved value; the save itself shows the failure.
async function saveSettings(next: ChatSettings): Promise<boolean> {
  try {
    await save.mutateAsync(next);

    return true;
  } catch {
    return false;
  }
}

// The inbox notice "spam was not removed" ends with this yes, so the inbox reads again after the save.
async function setOwnRemoval(enabled: boolean): Promise<void> {
  try {
    await saveOwnRemoval.mutateAsync(enabled);
    await queries.invalidateQueries({ queryKey: actionRequiredKey(props.channelId) });
  } catch {
    // The save shows the failure.
  }
}

async function setDuration(mode: DurationMode, event: Event): Promise<void> {
  if (!canWrite.value || !settings.data.value) return;

  const input = event.target;

  if (!(input instanceof HTMLInputElement)) return;

  const field = lengths.find((item) => item.mode === mode)?.field;

  if (!field) return;

  // An empty box is not 0: nothing is sent, and leaving the box shows the last number again.
  if (input.value.trim() === '') {
    rangeError.value = null;

    return;
  }

  const value = Number(input.value);
  const valid = Number.isInteger(value) && inRange(mode, value);

  rangeError.value = valid
    ? null
    : mode;

  if (!valid) return;

  const saved = await saveSettings({ ...settings.data.value, [field]: value });

  if (!saved && settings.data.value) {
    input.value = String(settings.data.value[field]);
  }
}

function closeDialog(open: boolean): void {
  if (!open) {
    dialog.value = null;
  }
}

async function confirm(): Promise<void> {
  const action = dialog.value;

  if (!action) return;

  try {
    if (action === 'ban') {
      if (!canMassBan.value || targets.value.length === 0) return;

      await ban.mutateAsync({ ids: targets.value, confirmedCount: shownCount.value });
      await raids.refetch();
    } else {
      if (!canClear.value) return;

      await clear.mutateAsync();
    }

    dialog.value = null;
    failure.value = '';
  } catch (error: unknown) {
    dialog.value = null;
    failure.value = errorText(error, t);
  }
}
</script>

<template>
  <PanelCard class="h-full" pad :title="$t('dashboard.chat.modTools.title')">
    <template #actions>
      <span class="text-sm text-muted-foreground">{{ $t('dashboard.chat.modTools.for', { name: channelName }) }}</span>
    </template>
    <div class="grid gap-6">
      <InlineNotice v-if="failure" tone="error" compact>
        {{ $t('dashboard.chat.modTools.failed') }} {{ failure }}
      </InlineNotice>
      <section v-if="canRead" class="grid gap-3">
        <h3 class="text-sm font-semibold">{{ $t('dashboard.chat.modTools.modes') }}</h3>
        <LoadingLine v-if="settings.isPending.value">{{ $t('dashboard.chat.modTools.loading') }}</LoadingLine>
        <InlineNotice
          v-else-if="settings.isError.value"
          tone="error"
          :error="settings.error.value"
          compact
          @retry="settings.refetch()"
        >
          {{ $t('dashboard.chat.modTools.loadFailed') }}
        </InlineNotice>
        <template v-else-if="settings.data.value">
          <!-- One row per mode: name and hint at the left; the number and the switch in fixed columns at the right,
               so every switch lines up (owner 2026-10-14: "sort these so they are visually better aligned"). -->
          <div
            v-for="mode in modeKeys"
            :key="mode"
            class="grid grid-cols-[minmax(0,1fr)_4.5rem_auto] items-center gap-x-3 gap-y-1
              [&_[data-slot=field-error]]:order-last [&_[data-slot=field-error]]:col-span-3"
          >
            <div class="min-w-0">
              <FieldLabel :for="`mode-${mode}`">
                {{ $t(`dashboard.chat.modTools.mode.${mode}`) }}
              </FieldLabel>
              <p class="text-xs text-muted-foreground">
                {{ $t(`dashboard.chat.modTools.hint.${mode}`, { value: lengthOf(mode, settings.data.value) }) }}
              </p>
            </div>
            <Field
              v-if="mode === 'slowMode' || mode === 'followersOnly' || mode === 'nonModeratorChatDelay'"
              :error="
                rangeError === mode
                  ? $t(`dashboard.chat.modTools.range.${mode}`)
                  : undefined
              "
              class="contents"
            >
              <NumberInput
                :data-duration="mode"
                :min="mode === 'followersOnly' ? 0 : 1"
                class="col-start-2 w-full"
                :aria-label="$t(`dashboard.chat.modTools.duration.${mode}`)"
                :model-value="lengthOf(mode, settings.data.value) ?? 0"
                :disabled="!canWrite || save.isPending.value"
                @change="setDuration(mode, $event)"
              />
            </Field>
            <Switch
              :id="`mode-${mode}`"
              :data-mode="mode"
              class="col-start-3"
              :model-value="settings.data.value[mode]"
              :disabled="!canWrite || save.isPending.value"
              @update:model-value="toggle(mode, $event)"
            />
          </div>
        </template>
        <InlineNotice v-if="shield.data.value === true" data-mod-tools-shield tone="error" compact>
          {{ $t('dashboard.chat.alarm.title.shield') }}
        </InlineNotice>
        <OwnPermissionNotice v-else-if="shieldPermission" :permission="shieldPermission" />
        <InlineNotice
          v-else-if="shield.isError.value"
          tone="error"
          :error="shield.error.value"
          compact
          @retry="shield.refetch()"
        >
          {{ $t('dashboard.chat.modTools.shieldFailed') }}
        </InlineNotice>
        <p class="text-xs text-muted-foreground">{{ $t('dashboard.chat.modTools.shieldNote') }}</p>
      </section>
      <ProtectionStatusSection v-if="canProtection" :channel-id="channelId" />
      <LockdownSection :channel-id="channelId" />
      <section v-if="canBan" class="grid gap-3">
        <h3 class="text-sm font-semibold">{{ $t('dashboard.chat.modTools.spam') }}</h3>
        <SpamEverywhereSwitch />
        <!-- Only in a channel without the bot, for a moderator there: their own yes for this one channel. -->
        <div
          v-if="ownRemoval.data.value?.applies"
          class="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-3"
        >
          <div class="min-w-0">
            <FieldLabel for="own-name-removal">
              {{ $t('dashboard.chat.modTools.ownNameRemoval') }}
            </FieldLabel>
            <p class="text-xs text-muted-foreground">
              {{ everywhereOn
                ? $t('dashboard.chat.modTools.ownNameRemovalCovered')
                : $t('dashboard.chat.modTools.ownNameRemovalHint', { name: channelName }) }}
            </p>
          </div>
          <Switch
            id="own-name-removal"
            data-own-name-removal
            :model-value="everywhereOn || ownRemoval.data.value.enabled"
            :disabled="everywhereOn || saveOwnRemoval.isPending.value"
            @update:model-value="setOwnRemoval"
          />
        </div>
        <InlineNotice
          v-else-if="ownRemoval.isError.value"
          tone="error"
          :error="ownRemoval.error.value"
          compact
          @retry="ownRemoval.refetch()"
        >
          {{ $t('dashboard.chat.modTools.ownNameRemovalFailed') }}
        </InlineNotice>
      </section>
      <section v-if="canReadRaids" class="grid gap-2">
        <h3 class="text-sm font-semibold">{{ $t('dashboard.chat.modTools.raids') }}</h3>
        <p v-if="raids.isPending.value" class="text-sm text-muted-foreground">
          {{ $t('dashboard.chat.modTools.loadingRaids') }}
        </p>
        <InlineNotice
          v-else-if="raids.isError.value"
          tone="error"
          :error="raids.error.value"
          compact
          @retry="raids.refetch()"
        >
          {{ $t('dashboard.chat.modTools.raidsFailed') }}
        </InlineNotice>
        <p v-else class="text-sm text-muted-foreground">
          {{ $t('dashboard.chat.modTools.raidCount', { count: targets.length }) }}
        </p>
        <!-- What the button reaches, read before it is pressed; the bot answers it to who may ban here. -->
        <MassBanChannelsSection v-if="canMassBan && canBan" :channel-id="channelId" />
        <Button
          v-if="canMassBan"
          variant="destructive"
          size="sm"
          class="justify-self-start"
          :loading="ban.isPending.value"
          :disabled="banDisabled"
          @click="openBanConfirm"
        >
          {{ $t('dashboard.chat.modTools.massBan') }}
        </Button>
        <MassBanListsSection v-if="canMassBan && canBan" :channel-id="channelId" />
      </section>
      <section v-if="canClear" class="grid gap-2">
        <h3 class="text-sm font-semibold">{{ $t('dashboard.chat.modTools.cleanup') }}</h3>
        <p class="text-sm text-muted-foreground">
          {{ $t('dashboard.chat.modTools.clearHint', { name: channelName }) }}
        </p>
        <Button variant="destructive" size="sm" class="justify-self-start" @click="dialog = 'clear'">
          {{ $t('dashboard.chat.modTools.clear') }}
        </Button>
      </section>
    </div>
  </PanelCard>
  <ConfirmDialog
    :open="dialog !== null"
    :title="$t(`dashboard.chat.modTools.confirm.${dialog}.title`)"
    :description="$t(`dashboard.chat.modTools.confirm.${dialog}.description`, { count: shownCount, name: channelName })"
    :action="$t(`dashboard.chat.modTools.confirm.${dialog}.action`)"
    :pending="ban.isPending.value || clear.isPending.value"
    @update:open="closeDialog"
    @confirm="confirm"
  />
</template>

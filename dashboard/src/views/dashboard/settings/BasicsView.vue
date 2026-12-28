<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel basics: command prefix, bot line marker, language, timezone, auto-join and whether commands and
// rewards stay on while offline. The fields are a
// draft until Save.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useBasics, useUpdateBasics, type ChannelBasics } from '@/api/settings';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import TimezoneSelect from '@/components/layout/TimezoneSelect.vue';
import { Button } from '@/components/ui/button';
import { Field } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectGroup,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { errorToast } from '@/composables/useActionToast';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useOffReason } from '@/composables/useOffReason';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { useTouched } from '@/composables/useTouched';
import { locales } from '@/i18n';
import { merge } from '@/lib/array';
import { sortedByText } from '@/lib/order';

import ActionRow from '@/components/layout/ActionRow.vue';

type Draft = {
  prefix: string;
  botLinePrefix: string;
  locale: string;
  timezone: string;
  autoJoin: boolean;
  keepActiveWhileOffline: boolean;
  viewerCasualFrom: string;
  viewerRegularFrom: string;
  viewerVeteranFrom: string;
};

const prefixPattern = /^\S{1,5}$/;
const linePattern = /^.{0,4}$/u;
const stepPattern = /^\d{1,7}$/;
const stepCeiling = 1_000_000;

// The three activity steps in the order the server checks them: each must be higher than the one before.
const steps = [
  'viewerCasualFrom',
  'viewerRegularFrom',
  'viewerVeteranFrom',
] as const;

type StepKey = (typeof steps)[number];

const stepRows = [
  {
    key: 'viewerCasualFrom',
    before: null,
    title: 'dashboard.settings.basics.activity.casual.title',
    description: 'dashboard.settings.basics.activity.casual.description',
  },
  {
    key: 'viewerRegularFrom',
    before: 'viewerCasualFrom',
    title: 'dashboard.settings.basics.activity.regular.title',
    description: 'dashboard.settings.basics.activity.regular.description',
  },
  {
    key: 'viewerVeteranFrom',
    before: 'viewerRegularFrom',
    title: 'dashboard.settings.basics.activity.veteran.title',
    description: 'dashboard.settings.basics.activity.veteran.description',
  },
] as const satisfies readonly {
  key: StepKey;
  before: StepKey | null;
  title: string;
  description: string;
}[];

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const { saveOff } = useOffReason();
const { check } = useTouched();
const basics = useBasics(channelId);
const save = useUpdateBasics(channelId);

function fromStored(stored: ChannelBasics) {
  return {
    prefix: stored.prefix,
    botLinePrefix: stored.botLinePrefix ?? '',
    locale: stored.locale ?? '',
    timezone: stored.timezone ?? '',
    autoJoin: stored.autoJoin,
    keepActiveWhileOffline: stored.keepActiveWhileOffline,
    viewerCasualFrom: String(stored.viewerCasualFrom),
    viewerRegularFrom: String(stored.viewerRegularFrom),
    viewerVeteranFrom: String(stored.viewerVeteranFrom),
  } as const satisfies Draft;
}

const stored = computed(() => fromStored(basics.data.value ?? {
  prefix: '',
  autoJoin: false,
  keepActiveWhileOffline: false,
  viewerCasualFrom: 10,
  viewerRegularFrom: 100,
  viewerVeteranFrom: 500,
}));

const {
  draft,
  dirty,
  submit,
  discard,
} = useSettingsDraft<Draft>({
  saved: () => stored.value,
  writable: () => can('setup:write'),
  canSend,
  send,
  refused: (error) => errorToast({ what: t('dashboard.settings.basics.saveFailed'), error }),
});

const prefixValid = computed(() => prefixPattern.test(draft.value.prefix));
const lineValid = computed(() => linePattern.test(draft.value.botLinePrefix));

// A step is a whole number from 1 to the ceiling; the order rule is checked on the numbers together.
const stepsAreNumbers = computed(() => steps.every((key) => inRange(draft.value[key])));
const stepsAreOrdered = computed(
  () => Number(draft.value.viewerCasualFrom) < Number(draft.value.viewerRegularFrom) &&
    Number(draft.value.viewerRegularFrom) < Number(draft.value.viewerVeteranFrom),
);
const stepsValid = computed(() => stepsAreNumbers.value && stepsAreOrdered.value);

function canSend(): boolean {
  return prefixValid.value && lineValid.value && stepsValid.value;
}

function submitChecked(): void {
  if (!check())
    return;

  submit();
}

function inRange(text: string): boolean {
  return stepPattern.test(text) && Number(text) >= 1 && Number(text) <= stepCeiling;
}

// The message sits on the step that breaks the rule: out of range, or not higher than the step before it.
function stepError(key: StepKey, before: StepKey | null): string | null {
  const form = draft.value;

  if (!inRange(form[key]))
    return t('dashboard.settings.basics.activity.rangeError');

  if (before !== null && inRange(form[before]) && Number(form[key]) <= Number(form[before]))
    return t('dashboard.settings.basics.activity.orderError');

  return null;
}

const state = computed<PanelState>(() => {
  if (basics.isError.value)
    return 'error';

  return basics.isPending.value
    ? 'loading'
    : 'ready';
});

// Each language is named in its own language, so a reader finds theirs without reading the current one.
function languageName(tag: string): string {
  return new Intl.DisplayNames([tag], { type: 'language' }).of(tag) ?? tag;
}

const languages = computed(() => {
  const known: readonly string[] = locales;

  const chosen = draft.value.locale;

  const options = known.includes(chosen) || chosen === ''
    ? known
    : merge(known, [chosen]);

  return sortedByText(options, languageName);
});

async function send(form: Draft): Promise<void> {
  await save.mutateAsync({
    prefix: form.prefix,
    botLinePrefix: form.botLinePrefix,
    locale: form.locale === ''
      ? null
      : form.locale,
    timezone: form.timezone === ''
      ? null
      : form.timezone,
    autoJoin: form.autoJoin,
    keepActiveWhileOffline: form.keepActiveWhileOffline,
    viewerCasualFrom: Number(form.viewerCasualFrom),
    viewerRegularFrom: Number(form.viewerRegularFrom),
    viewerVeteranFrom: Number(form.viewerVeteranFrom),
  });

  toast.success(t('dashboard.settings.basics.saved'));
}
</script>

<template>
  <PanelCard
    data-view="basics"
    class="shrink-0"
    pad
    :title="$t('dashboard.settings.basics.title')"
    :description="$t('dashboard.settings.basics.description')"
    :state="state"
    :error-text="$t('dashboard.settings.basics.loadFailed')"
    :error="basics.error.value"
    @retry="basics.refetch()"
  >
    <RowGroup>
      <ActionRow
        :title="$t('dashboard.settings.basics.prefix.title')"
        :description="$t('dashboard.settings.basics.prefix.description')"
      >
        <Field
          class="w-40"
          :error="prefixValid ? undefined : $t('dashboard.settings.basics.prefix.invalid')"
        >
          <Input
            v-model="draft.prefix"
            maxlength="5"
            :aria-label="$t('dashboard.settings.basics.prefix.title')"
            :disabled="!can('setup:write')"
          />
        </Field>
      </ActionRow>
      <ActionRow
        :title="$t('dashboard.settings.basics.botLinePrefix.title')"
        :description="$t('dashboard.settings.basics.botLinePrefix.description')"
      >
        <Field
          class="w-40"
          :error="lineValid ? undefined : $t('dashboard.settings.basics.botLinePrefix.invalid')"
        >
          <Input
            v-model="draft.botLinePrefix"
            maxlength="4"
            :aria-label="$t('dashboard.settings.basics.botLinePrefix.title')"
            :disabled="!can('setup:write')"
          />
        </Field>
      </ActionRow>
      <ActionRow
        :title="$t('dashboard.settings.basics.locale.title')"
        :description="$t('dashboard.settings.basics.locale.description')"
      >
        <Select v-model="draft.locale" :disabled="!can('setup:write')">
          <SelectTrigger
            class="w-56"
            :aria-label="$t('dashboard.settings.basics.locale.title')"
          >
            <SelectValue :placeholder="$t('dashboard.settings.basics.locale.placeholder')" />
          </SelectTrigger>
          <SelectContent position="popper" align="end">
            <SelectGroup>
              <SelectItem v-for="tag in languages" :key="tag" :value="tag" :lang="tag">{{
                languageName(tag)
              }}</SelectItem>
            </SelectGroup>
          </SelectContent>
        </Select>
      </ActionRow>
      <ActionRow
        :title="$t('dashboard.settings.basics.timezone.title')"
        :description="$t('dashboard.settings.basics.timezone.description')"
      >
        <TimezoneSelect v-model="draft.timezone" :disabled="!can('setup:write')" />
      </ActionRow>
      <SettingRow
        v-model="draft.autoJoin"
        :disabled="!can('setup:write')"
        :title="$t('dashboard.settings.basics.autoJoin.title')"
        :description="$t('dashboard.settings.basics.autoJoin.description')"
      />
      <SettingRow
        v-model="draft.keepActiveWhileOffline"
        :disabled="!can('setup:write')"
        :title="$t('dashboard.settings.basics.keepActiveWhileOffline.title')"
        :description="$t('dashboard.settings.basics.keepActiveWhileOffline.description')"
      />
    </RowGroup>
    <section class="mt-4 flex flex-col gap-2" aria-labelledby="activity-levels-title">
      <div class="px-1">
        <h3 id="activity-levels-title" class="text-sm font-medium">
          {{ $t('dashboard.settings.basics.activity.title') }}
        </h3>
        <p class="text-sm text-muted-foreground">
          {{ $t('dashboard.settings.basics.activity.description') }}
        </p>
      </div>
      <RowGroup>
        <!-- list-order: activity steps climb from casual to veteran; each must be higher than the one before -->
        <ActionRow
          v-for="row in stepRows"
          :key="row.key"
          :title="$t(row.title)"
          :description="$t(row.description)"
        >
          <Field class="w-40" :error="stepError(row.key, row.before) ?? undefined">
            <Input
              v-model="draft[row.key]"
              inputmode="numeric"
              maxlength="7"
              :aria-label="$t(row.title)"
              :disabled="!can('setup:write')"
            />
          </Field>
        </ActionRow>
      </RowGroup>
    </section>
    <template v-if="can('setup:write')" #footer>
      <div class="flex w-full items-center justify-end gap-2">
        <Button
          variant="ghost"
          size="sm"
          :disabled="save.isPending.value"
          :disabled-reason="dirty ? undefined : $t('common.off.nothingToUndo')"
          @click="discard"
        >
          {{ $t('dashboard.settings.basics.discard') }}
        </Button>
        <Button
          size="sm"
          :variant="dirty ? 'default' : 'outline'"
          :loading="save.isPending.value"
          :disabled-reason="saveOff({ dirty })"
          @click="submitChecked"
        >
          {{ $t('dashboard.settings.basics.save') }}
        </Button>
      </div>
    </template>
  </PanelCard>
</template>

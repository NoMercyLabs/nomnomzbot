<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fields of a feed, shared by the New dialog and the editor: its name, how the data arrives (the bot polls an
// address, the bot listens on a socket, or the source pushes to a link the bot gives), the secret and the fields.
import type { AcceptableValue } from 'reka-ui';
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';

import { eventFeedKinds, useEventFeedPresets } from '@/api/customEventFeeds';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { Field, FieldInfo, FieldLabel, FieldTitle } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectGroup,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Spinner } from '@/components/ui/spinner';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';

import { noPreset, withPreset, type EventFeedForm } from '../eventFeedForm';
import FieldMapEditor from './FieldMapEditor.vue';

defineProps<{ hasSecret: boolean }>();

const form = defineModel<EventFeedForm>('form', { required: true });
const base = useId();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const presets = useEventFeedPresets(channelId);
const presetState = usePanelState(presets);

const kindOptions = computed(() =>
  eventFeedKinds.map((value) => ({
    value,
    label: t(`dashboard.settings.customEventFeeds.kind.${value}`),
  })));

const presetOptions = computed(() =>
  (presets.data.value ?? []).filter((preset) => preset.sourceKind === form.value.kind));

function pickPreset(key: AcceptableValue): void {
  form.value = withPreset(form.value, String(key), presetOptions.value);
}
</script>

<template>
  <Field>
    <FieldLabel :for="`${base}-display-name`">
      {{ $t('dashboard.settings.customEventFeeds.displayName') }}
    </FieldLabel>
    <Input
      :id="`${base}-display-name`"
      v-model="form.displayName"
      data-field="display-name"
      maxlength="100"
      :placeholder="$t('dashboard.settings.customEventFeeds.displayNamePlaceholder')"
    />
  </Field>
  <Field>
    <FieldLabel :for="`${base}-name`">
      {{ $t('dashboard.settings.customEventFeeds.name') }}
      <FieldInfo>
        {{ $t('dashboard.settings.customEventFeeds.nameHelp', { name: form.name || '...' }) }}
      </FieldInfo>
    </FieldLabel>
    <Input
      :id="`${base}-name`"
      v-model="form.name"
      data-field="name"
      class="font-mono"
      maxlength="50"
      :placeholder="$t('dashboard.settings.customEventFeeds.namePlaceholder')"
    />
  </Field>

  <Field>
    <FieldTitle>
      {{ $t('dashboard.settings.customEventFeeds.kind.title') }}
      <FieldInfo>{{ $t(`dashboard.settings.customEventFeeds.kind.${form.kind}Help`) }}</FieldInfo>
    </FieldTitle>
    <SegmentedControl
      v-model="form.kind"
      data-field="kind"
      :label="$t('dashboard.settings.customEventFeeds.kind.title')"
      :options="kindOptions"
    />
  </Field>

  <Field v-if="presetOptions.length > 0">
    <FieldLabel :for="`${base}-preset`">
      {{ $t('dashboard.settings.customEventFeeds.preset.title') }}
    </FieldLabel>
    <Select :model-value="form.presetKey" @update:model-value="pickPreset">
      <SelectTrigger :id="`${base}-preset`" data-field="preset">
        <SelectValue />
      </SelectTrigger>
      <SelectContent position="popper">
        <SelectGroup>
          <SelectItem :value="noPreset">
            {{ $t('dashboard.settings.customEventFeeds.preset.none') }}
          </SelectItem>
          <SelectItem v-for="preset in presetOptions" :key="preset.key" :value="preset.key">
            {{ preset.displayName }}
          </SelectItem>
        </SelectGroup>
      </SelectContent>
    </Select>
  </Field>
  <p
    v-else-if="presetState === 'loading'"
    role="status"
    data-presets-loading
    class="flex items-center gap-2 text-sm text-muted-foreground"
  >
    <Spinner aria-hidden="true" />
    {{ $t('dashboard.settings.customEventFeeds.preset.loading') }}
  </p>
  <InlineNotice
    v-else-if="presetState === 'error'"
    data-presets-failed
    tone="error"
    :error="presets.error.value"
    compact
    :on-retry="() => void presets.refetch()"
  >
    {{ $t('dashboard.settings.customEventFeeds.preset.failed') }}
  </InlineNotice>

  <Field v-if="form.kind !== 'push'">
    <FieldLabel :for="`${base}-address`">
      {{ $t('dashboard.settings.customEventFeeds.address') }}
    </FieldLabel>
    <Input
      :id="`${base}-address`"
      v-model="form.endpointUrl"
      data-field="address"
      class="font-mono"
      maxlength="500"
      :placeholder="$t(`dashboard.settings.customEventFeeds.addressPlaceholder.${form.kind}`)"
    />
  </Field>

  <Field v-if="form.kind === 'poll'">
    <FieldLabel :for="`${base}-interval`">
      {{ $t('dashboard.settings.customEventFeeds.interval') }}
      <FieldInfo>{{ $t('dashboard.settings.customEventFeeds.intervalHelp') }}</FieldInfo>
    </FieldLabel>
    <NumberInput
      :id="`${base}-interval`"
      v-model="form.interval"
      data-field="interval"
      as-text
      :min="1"
      class="w-32!"
    />
  </Field>

  <Field>
    <FieldLabel :for="`${base}-secret`">
      {{ $t('dashboard.settings.customEventFeeds.secret') }}
      <FieldInfo>{{ $t(`dashboard.settings.customEventFeeds.secretHelp.${form.kind}`) }}</FieldInfo>
    </FieldLabel>
    <Input
      :id="`${base}-secret`"
      v-model="form.authSecret"
      data-field="secret"
      type="password"
      autocomplete="off"
      :placeholder="hasSecret ? $t('dashboard.settings.customEventFeeds.secretKept') : ''"
    />
  </Field>

  <Field>
    <FieldTitle>
      {{ $t('dashboard.settings.customEventFeeds.fields.title') }}
      <FieldInfo>{{ $t('dashboard.settings.customEventFeeds.fields.help') }}</FieldInfo>
    </FieldTitle>
    <FieldMapEditor v-model="form.fields" />
  </Field>
</template>

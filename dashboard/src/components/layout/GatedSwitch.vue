<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// An on/off setting: a Switch for a person who holds the permission `action`, an on/off badge for everyone
// else. It carries its own permission check, so a view never pairs a Switch with an EnabledState by hand.
// `platform` reads the platform admin keys instead of the channel keys.
// Other attributes (aria-labelledby, data-*, id) go to the Switch only; the badge has nothing to press.
import EnabledState from '@/components/layout/EnabledState.vue';
import { Checkbox } from '@/components/ui/checkbox';
import { OffReason } from '@/components/ui/off-reason';
import { Switch } from '@/components/ui/switch';
import { useCan } from '@/composables/useCan';
import { usePlatformCan } from '@/composables/usePlatformCan';

defineOptions({ inheritAttrs: false });

const props = withDefaults(
  defineProps<{
    action: string;
    ariaLabel?: string;
    disabled?: boolean;
    // Why the switch is off limits right now, for a person who may change it otherwise.
    disabledReason?: string;
    platform?: boolean;
    // The value waits for the Save of its form, so it is a checkbox: a switch saves at once.
    waits?: boolean;
  }>(),
  {
    ariaLabel: undefined,
    disabled: false,
    disabledReason: undefined,
    platform: false,
    waits: false,
  },
);

const checked = defineModel<boolean>({ default: false });
const { can } = props.platform
  ? usePlatformCan()
  : useCan();
</script>

<template>
  <EnabledState v-if="!can(action)" :enabled="checked" :title="$t('common.readOnly')" />
  <OffReason v-else-if="disabledReason !== undefined" :reason="disabledReason">
    <Switch
      v-bind="$attrs"
      :model-value="checked"
      disabled
      :aria-label="ariaLabel"
    />
  </OffReason>
  <component
    :is="waits ? Checkbox : Switch"
    v-else
    v-bind="$attrs"
    v-model="checked"
    :disabled="disabled"
    :aria-label="ariaLabel"
  />
</template>

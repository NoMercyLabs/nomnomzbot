<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one "who may use this" picker: every role from the lowest allowed one up, in words. The value stays the
// bot's own role name. Attributes (aria-label, data-*) land on the trigger.
import { computed } from 'vue';

import { rungNames } from '@/api/permissions';
import OptionSelect from '@/components/layout/OptionSelect.vue';
import { withStoredChoice } from '@/components/layout/storedChoice';
import { useLabelOr } from '@/composables/useWordsFor';

const props = withDefaults(
  defineProps<{
    lowest?: string;
    disabled?: boolean;
  }>(),
  {
    lowest: 'Everyone',
    disabled: false,
  },
);

const role = defineModel<string>({ default: '' });
const labelOr = useLabelOr();
const wordOf = (name: string): string => labelOr(`common.whoMay.${name}`, name);

const options = computed(() => {
  const lowestAt = rungNames.indexOf(props.lowest);
  const allowed = rungNames.slice(Math.max(0, lowestAt));
  const choices = allowed.map((name) => ({ value: name, label: wordOf(name) }));

  return withStoredChoice(choices, role.value, wordOf(role.value));
});
</script>

<template>
  <OptionSelect v-model="role" :options="options" :disabled="disabled" />
</template>

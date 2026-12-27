<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import type { JsonObject, JsonValue } from '@/lib/json';
// A settings form built from declared fields: the overlay page and the script page share it.
// The form keeps its own unsaved copy. A field the person did not change follows the saved value;
// a changed field stays, also after a refused save. A new owner (another overlay or script) takes
// every saved value again. Inside a frame, leaving with a change asks first; the code editor
// (`embedded`) asks by itself.
// "Changed" means the value differs from the default; Save is on when the form differs from what is saved.
// The page gives the card's state and the words; the form gives the groups, the dirty state and Save.
import Save from '~icons/nnz/floppy-disk';
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import type { WidgetSettingsField } from '@/api/widgets';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { useLocalizedText } from '@/composables/useLocalizedText';
import type { PanelState } from '@/composables/usePanelState';
import { useUnsavedGuard } from '@/composables/useUnsavedGuard';
import { errorText as failureText } from '@/lib/errors';
import { humanize } from '@/lib/text';

import OverlaySettingField from './OverlaySettingField.vue';
import type { SettingsFormLabels } from './settingsFormLabels';
import { defaultOf, sameValue } from './settingField';

type Values = JsonObject;
type SaveResult = 'none' | 'saved' | 'failed';

const props = withDefaults(defineProps<{
  fields: WidgetSettingsField[];
  saved: Values;
  // What the form belongs to; a new owner takes the saved values again and clears the last result.
  owner: string;
  canWrite: boolean;
  labels: SettingsFormLabels;
  // Resolves when the save is stored; a rejection is the refusal the form shows.
  save: (values: Values) => Promise<void>;
  state?: PanelState;
  emptyText?: string;
  errorText?: string;
  // The failed load, for the reason the server gave (see PanelCard).
  error?: Error | null;
  // Changes a form that was closed before left unsaved; the form starts with them.
  unsaved?: Values;
  // Inside a tool window, which already draws the box and the title.
  embedded?: boolean;
}>(), {
  state: 'ready',
  emptyText: undefined,
  errorText: undefined,
  error: undefined,
  unsaved: undefined,
});
// `change` gives every value as the form holds it now, and whether it differs from what is saved.
const emit = defineEmits<{ retry: []; change: [values: Values, edited: boolean] }>();

const { t } = useI18n();
const text = useLocalizedText();

function valueIn(values: Values, field: WidgetSettingsField): JsonValue | undefined {
  return field.key in values
    ? values[field.key]
    : defaultOf(field);
}

function savedValue(field: WidgetSettingsField): JsonValue | undefined {
  return valueIn(props.saved, field);
}

const draft = ref<Values>({});
const result = ref<SaveResult>('none');
const reason = ref<string>('');
const saving = ref<boolean>(false);
// The saved values of the last moment that no save was on its way.
let settled: Values = props.saved;

function takeSaved(): void {
  draft.value = Object.fromEntries(props.fields.map((field) => [field.key, savedValue(field)]));
}

function start(): void {
  settled = props.saved;
  takeSaved();

  const kept = props.fields
    .map((field) => field.key)
    .filter((key) => props.unsaved && key in props.unsaved)
    .map((key) => [key, props.unsaved?.[key]]);

  draft.value = { ...draft.value, ...Object.fromEntries(kept) };
}

// The code editor changes the fields while its form is open: a value the person changed stays, every other field
// takes its saved value or the new default.
function follow(before: readonly WidgetSettingsField[]): void {
  const kept = before
    .filter((old) => !sameValue(draft.value[old.key], savedValue(old)))
    .filter((old) => props.fields.some((field) => field.key === old.key && field.type === old.type))
    .map((old) => [old.key, draft.value[old.key]]);

  takeSaved();
  draft.value = { ...draft.value, ...Object.fromEntries(kept) };

  // The preview was told the old values, defaults included.
  if (props.unsaved) {
    tellChange();
  }
}

watch([() => props.owner, () => props.fields], ([owner], [ownerBefore, fieldsBefore]) => {
  if (owner === ownerBefore && fieldsBefore?.length) {
    follow(fieldsBefore);
  } else {
    start();
  }
}, { immediate: true });

watch(
  () => props.owner,
  () => {
    result.value = 'none';
  },
);

// A change made elsewhere (the code editor, another person) reaches every field the person did not
// change, so the form does not count it as typed work and Save does not write the old value back.
// During a save `saved` already shows the new values and goes back when the bot refuses: that is no
// change made elsewhere, so the form waits and compares with what was really saved.
watch(() => JSON.stringify(props.saved), () => {
  if (saving.value) return;

  const before = settled;
  const untouched = props.fields
    .filter((field) => sameValue(draft.value[field.key], valueIn(before, field)))
    .map((field) => [field.key, savedValue(field)]);

  settled = props.saved;
  draft.value = { ...draft.value, ...Object.fromEntries(untouched) };
});

const edited = computed<WidgetSettingsField[]>(() =>
  props.fields.filter((field) => !sameValue(draft.value[field.key], savedValue(field))),
);
const dirty = computed<boolean>(() => edited.value.length > 0);

function isChanged(field: WidgetSettingsField): boolean {
  return !sameValue(draft.value[field.key], defaultOf(field));
}

function tellChange(): void {
  emit('change', { ...props.saved, ...draft.value }, dirty.value);
}

function set(key: string, value: JsonValue | undefined): void {
  draft.value = { ...draft.value, [key]: value };
  result.value = 'none';
  tellChange();
}

// A per-type field shows only while its controlling setting (the Drop Game type) has its value.
// A hidden field stays in the draft, so a switch and a switch back keep every value.
function isShown(field: WidgetSettingsField): boolean {
  if (!field.showWhenKey)
    return true;

  return String(draft.value[field.showWhenKey] ?? '') === (field.showWhenValue ?? '');
}

interface Group {
  name: string;
  fields: WidgetSettingsField[];
}
const groups = computed<Group[]>(() => {
  const byName = new Map();

  for (const field of props.fields.filter(isShown)) {
    const lastKeyPart = field.group.key.split('.').pop() ?? '';
    const name = text(field.group, humanize(lastKeyPart));

    byName.set(name, [...(byName.get(name) ?? []), field]);
  }

  return [...byName].map(([name, list]) => ({ name, fields: list }) as const satisfies Group);
});

const hint = computed<string>(() => {
  if (result.value === 'failed')
    return `${props.labels.failed} ${reason.value}`.trim();

  if (dirty.value)
    return props.labels.unsaved;

  return result.value === 'saved'
    ? props.labels.saved
    : props.labels.allSaved;
});

// Only the edited values travel over the saved map, so keys the schema does not list are kept.
async function submit(): Promise<void> {
  const changes: Values = Object.fromEntries(
    edited.value.map((field) => [field.key, draft.value[field.key]]),
  );

  saving.value = true;

  try {
    await props.save({ ...props.saved, ...changes });
    settled = props.saved;
    takeSaved();
    result.value = 'saved';
    tellChange();
  } catch (failure) {
    reason.value = failureText(failure, t);
    result.value = 'failed';
  } finally {
    saving.value = false;
  }
}

if (!props.embedded) {
  useUnsavedGuard({
    dirty: () => props.canWrite && dirty.value,
    save: async () => {
      await submit();

      return result.value === 'saved';
    },
    discard: () => {
      takeSaved();
      tellChange();
    },
  });
}
</script>

<template>
  <PanelCard
    tier="lead"
    :title="labels.title"
    :headless="embedded"
    :flush="embedded"
    :state="state"
    :empty-text="emptyText"
    :error-text="errorText"
    :error="error"
    @retry="emit('retry')"
  >
    <!-- Keyed by owner: another overlay gets new controls, so an old Undo cannot reach it. -->
    <fieldset
      v-if="fields.length > 0"
      :key="owner"
      :disabled="!canWrite"
      class="@container grid min-w-0 gap-4"
    >
      <section v-for="group in groups" :key="group.name" class="grid min-w-0 grid-cols-1 gap-2">
        <h3 class="px-1 text-sm font-medium text-muted-foreground">{{ group.name }}</h3>
        <RowGroup>
          <OverlaySettingField
            v-for="field in group.fields"
            :key="field.key"
            :field="field"
            :value="draft[field.key]"
            :changed="isChanged(field)"
            @update="set(field.key, $event)"
            @reset="set(field.key, defaultOf(field))"
          />
        </RowGroup>
      </section>
    </fieldset>
    <slot v-else />

    <template v-if="state === 'ready' && fields.length > 0 && canWrite" #footer>
      <span
        class="min-w-0 flex-1 text-sm"
        :class="result === 'failed' ? 'text-destructive' : 'text-muted-foreground'"
        role="status"
        aria-live="polite"
      >{{ hint }}</span>
      <Button
        data-save
        :variant="dirty ? 'default' : 'outline'"
        size="sm"
        :loading="saving"
        :disabled-reason="dirty ? undefined : $t('common.off.noChanges')"
        @click="submit"
      >
        <Save aria-hidden="true" />
        {{ labels.save }}
      </Button>
    </template>
  </PanelCard>
</template>

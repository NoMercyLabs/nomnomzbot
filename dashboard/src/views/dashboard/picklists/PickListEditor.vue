<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open pick list beside the list: its name (renamed on its own through the shared rename control, which sends
// the saved description and entries with only the name changed), a short description and the entries, one per
// line. Save sends the description and entries back and the server replaces the old entries. Delete first counts the pipeline
// steps that use the list and shows the count in the confirm.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  fetchPickListBlastRadius,
  fetchPickListRenameBlastRadius,
  useSavePickList,
  type PickList,
} from '@/api/pickLists';
import DetailClose from '@/components/layout/DetailClose.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RenameControl from '@/components/layout/RenameControl.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useUnsavedGuard } from '@/composables/useUnsavedGuard';
import { errorText, fieldErrorLines } from '@/lib/errors';
import { consequenceLines } from '@/views/dashboard/scripts/components/blastLines';

import {
  draftFromForm,
  formFromPickList,
  formProblem,
  maxDescriptionLength,
  maxItemLength,
  maxItems,
  maxNameLength,
  nameSlug,
  type PickListForm,
} from './pickListForm';

const props = defineProps<{ list: PickList }>();
const emit = defineEmits<{ remove: [list: PickList] }>();

const { t, te } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSavePickList(channelId);

const form = ref<PickListForm>(formFromPickList(props.list));
const failure = ref<string | null>(null);
const confirmOpen = ref(false);
const consequences = ref<string[]>([]);

const writable = computed<boolean>(() => can('picklists:write'));
const saved = computed<PickListForm>(() => formFromPickList(props.list));
const fields = ['description', 'items'] as const;
const dirtyCount = computed<number>(() =>
  fields.filter((field) => form.value[field] !== saved.value[field]).length);
const unsaved = computed<string>(() =>
  dirtyCount.value === 0
    ? ''
    : t('dashboard.picklists.editor.unsaved', { count: dirtyCount.value }),
);

// The rename sends the saved description and entries with only the name changed; the id stays.
async function rename(name: string): Promise<void> {
  const slug = nameSlug(name);

  if (slug === '')
    throw new Error(t('dashboard.picklists.dialog.problem.nameRequired'));

  await save.mutateAsync({
    existing: props.list,
    draft: {
      name: slug,
      description: props.list.description ?? null,
      items: [...props.list.items],
    },
  });
}

// What still uses the old name, one line per kind, so the rename can warn before it saves.
async function renameConsequences(): Promise<string[]> {
  const radius = await fetchPickListRenameBlastRadius(props.list.id);

  return consequenceLines(radius, t, te);
}

async function submit(): Promise<boolean> {
  const named = { ...form.value, name: props.list.name } as const satisfies PickListForm;
  const problem = formProblem(named);

  failure.value = problem === undefined
    ? null
    : t(`dashboard.picklists.dialog.problem.${problem}`, {
        name: maxNameLength,
        description: maxDescriptionLength,
        items: maxItems,
        item: maxItemLength,
      });

  if (failure.value !== null)
    return false;

  const draft = draftFromForm(named);

  // The saved copy trims the lines, so the form takes the same shape and counts as saved.
  form.value = formFromPickList({ ...props.list, ...draft });

  try {
    await save.mutateAsync({ existing: props.list, draft });

    return true;
  } catch (error) {
    failure.value = [errorText(error, t), ...fieldErrorLines(error)].join(' ');

    return false;
  }
}

async function askDelete(): Promise<void> {
  failure.value = null;

  try {
    consequences.value = consequenceLines(
      await fetchPickListBlastRadius(props.list.id),
      t,
      te,
      t('dashboard.picklists.delete.nothing'),
    );

    confirmOpen.value = true;
  } catch (error) {
    failure.value = errorText(error, t);
  }
}

function discard(): void {
  failure.value = null;
  form.value = formFromPickList(props.list);
}

// Typed work makes another row, Escape, Back or another route ask: save, discard or stay.
useUnsavedGuard({
  dirty: () => writable.value && dirtyCount.value > 0,
  save: submit,
  discard,
});

function remove(): void {
  confirmOpen.value = false;
  // A deleted list has no typed work left to ask about.
  discard();
  emit('remove', props.list);
}
</script>

<template>
  <PanelCard data-picklist-editor tier="lead" pad :title="$t('dashboard.picklists.editor.title')">
    <template #actions>
      <DetailClose />
    </template>
    <div class="grid gap-4">
      <RenameControl
        heading
        :name="list.name"
        :can-write="writable"
        :max-length="maxNameLength"
        :save="rename"
        :consequences="renameConsequences"
      />
      <Field>
        <FieldLabel for="picklist-edit-description">{{ $t("dashboard.picklists.dialog.descriptionLabel") }}</FieldLabel>
        <Input id="picklist-edit-description"
               v-model="form.description"
               data-picklist-description
               autocomplete="off"
               :readonly="!writable"
               :maxlength="maxDescriptionLength"
        />
      </Field>
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="picklist-edit-items">{{ $t("dashboard.picklists.dialog.items") }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.picklists.dialog.itemsHelp", { items: maxItems }) }}</FieldInfo>
        </div>
        <Textarea id="picklist-edit-items"
                  v-model="form.items"
                  data-picklist-items
                  rows="10"
                  :readonly="!writable"
        />
      </Field>
      <InlineNotice v-if="failure" tone="error" compact>{{ failure }}</InlineNotice>
    </div>
    <template v-if="writable || can('picklists:delete')" #footer>
      <EditorFooter
        v-model:confirm-open="confirmOpen"
        :delete-label="can('picklists:delete') ? $t('dashboard.picklists.editor.delete') : undefined"
        :discard-label="writable ? $t('dashboard.picklists.editor.discard') : undefined"
        :save-label="writable ? $t('dashboard.picklists.editor.save') : undefined"
        :unsaved="unsaved"
        :can-save="dirtyCount > 0"
        :saving="save.isPending.value"
        :confirm-title="$t('dashboard.picklists.delete.title', { name: list.name })"
        :confirm-description="$t('dashboard.picklists.delete.description')"
        :consequences="consequences"
        :confirm-action="$t('dashboard.picklists.delete.action')"
        @ask-delete="askDelete"
        @confirm-delete="remove"
        @discard="discard"
        @save="submit"
      />
    </template>
  </PanelCard>
</template>

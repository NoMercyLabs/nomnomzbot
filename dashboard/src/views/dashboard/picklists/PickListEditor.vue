<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open pick list beside the list: its name (it can change), a short description and the entries, one per
// line. Save sends the whole list back and the server replaces the old entries. Delete first counts the pipeline
// steps that use the list and shows the count in the confirm.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { fetchPickListBlastRadius, useSavePickList, type PickList } from '@/api/pickLists';
import DetailClose from '@/components/layout/DetailClose.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';
import { blastLines } from '@/views/dashboard/scripts/components/blastLines';

import {
  draftFromForm,
  formFromPickList,
  formProblem,
  maxDescriptionLength,
  maxItemLength,
  maxItems,
  maxNameLength,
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
const fields = ['name', 'description', 'items'] as const;
const dirtyCount = computed<number>(() =>
  fields.filter((field) => form.value[field] !== saved.value[field]).length);
const unsaved = computed<string>(() =>
  dirtyCount.value === 0
    ? ''
    : t('dashboard.picklists.editor.unsaved', { count: dirtyCount.value }),
);

async function submit(): Promise<void> {
  const problem = formProblem(form.value);

  failure.value = problem === undefined
    ? null
    : t(`dashboard.picklists.dialog.problem.${problem}`, {
        name: maxNameLength,
        description: maxDescriptionLength,
        items: maxItems,
        item: maxItemLength,
      });

  if (failure.value !== null) return;

  try {
    await save.mutateAsync({ existing: props.list, draft: draftFromForm(form.value) });
  } catch (error) {
    failure.value = [errorText(error, t), ...fieldErrorLines(error)].join(' ');
  }
}

async function askDelete(): Promise<void> {
  failure.value = null;

  try {
    const lines = blastLines(await fetchPickListBlastRadius(props.list.id), t, te);

    consequences.value = lines.length > 0
      ? lines
      : [t('dashboard.picklists.delete.nothing')];

    confirmOpen.value = true;
  } catch (error) {
    failure.value = errorText(error, t);
  }
}

function discard(): void {
  failure.value = null;
  form.value = formFromPickList(props.list);
}

function remove(): void {
  confirmOpen.value = false;
  emit('remove', props.list);
}
</script>

<template>
  <PanelCard data-picklist-editor tier="lead" pad :title="list.name">
    <template #actions>
      <DetailClose />
    </template>
    <div class="grid gap-4">
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="picklist-edit-name">{{ $t("dashboard.picklists.dialog.name") }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.picklists.dialog.nameHelp") }}</FieldInfo>
        </div>
        <Input id="picklist-edit-name"
               v-model="form.name"
               data-picklist-name
               autocomplete="off"
               :readonly="!writable"
               :maxlength="maxNameLength"
        />
      </Field>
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

<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<script setup lang="ts">
// The open clip beside the list: the name people see, the volume, the cooldown, who may play it from chat and the
// chat word. The audio file and the short name stay as uploaded; upload a new clip to change the sound. Delete
// first counts the places that use the clip and shows the count in the confirm.
import { useI18n } from 'vue-i18n';

import { rungNames } from '@/api/permissions';
import { fetchSoundClipBlastRadius, useSaveSoundClip, type SoundClip } from '@/api/soundClips';
import DurationInput from '@/components/layout/DurationInput.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import RenameControl from '@/components/layout/RenameControl.vue';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';
import { ensureWords, type WordsLoader } from '@/i18n';
import { blastLines } from '@/views/dashboard/scripts/components/blastLines';

import {
  changeFromForm,
  editFormFrom,
  editProblem,
  maxTriggerLength,
  maxVolume,
  type EditForm,
} from './soundClipForm';

const props = defineProps<{ clip: SoundClip }>();

defineEmits<{ remove: [] }>();

const { t, te } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSaveSoundClip(channelId);

// The role names live with the permissions page; this picker shows the same words.
const roleWords: WordsLoader = (locale) =>
  import(`@/views/dashboard/settings/permissions/i18n/${locale}.json`);

void ensureWords(roleWords);

// Read with t, which draws again when the words arrive.
const roleLabel = (level: string): string => t(`dashboard.settings.permissions.role.${level}`);

// A rename sends the clip as saved, with only the new display name: unsaved edits in the form stay unsent.
async function rename(displayName: string): Promise<void> {
  await save.mutateAsync({
    id: props.clip.id,
    change: { ...changeFromForm(editFormFrom(props.clip), props.clip.isEnabled), displayName },
  });
}

// The name belongs to the rename control, so a later save never sends a stale name back.
async function send(form: EditForm, isEnabled: boolean): Promise<void> {
  await save.mutateAsync({
    id: props.clip.id,
    change: { ...changeFromForm(form, isEnabled), displayName: props.clip.displayName },
  });
}

function problemText(form: EditForm): string | undefined {
  const problem = editProblem(form);

  return problem === undefined
    ? undefined
    : t(`dashboard.sounds.dialog.problem.${problem}`, {
        max: maxVolume,
        trigger: maxTriggerLength,
      });
}

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<EditForm>({
  saved: () => editFormFrom(props.clip),
  problem: problemText,
  send: (draft) => send(draft, props.clip.isEnabled),
});

async function countConsequences(): Promise<string[]> {
  const lines = blastLines(await fetchSoundClipBlastRadius(props.clip.id), t, te);

  return lines.length > 0
    ? lines
    : [t('dashboard.sounds.delete.nothing')];
}
</script>

<template>
  <ResourceEditor
    data-sound-editor
    :title="clip.displayName"
    :writable="can('sounds:write')"
    :deletable="can('sounds:write')"
    :dirty-count="dirtyCount"
    :saving="save.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.sounds.delete.title', { name: clip.displayName })"
    :confirm-description="$t('dashboard.sounds.delete.description')"
    :confirm-action="$t('dashboard.sounds.delete.action')"
    :count-consequences="countConsequences"
    @save="submit"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <template #actions>
      <LabeledSwitch
        action="sounds:write"
        :label="$t('resourceEditor.enabled')"
        :help="$t('resourceEditor.enabledHelp')"
        :model-value="clip.isEnabled"
        @update:model-value="attempt(() => send(editFormFrom(clip), !clip.isEnabled))"
      />
    </template>
    <p class="text-sm text-muted-foreground">{{ $t("dashboard.sounds.dialog.editDescription") }}</p>
    <Field>
      <FieldLabel>{{ $t("dashboard.sounds.dialog.displayName") }}</FieldLabel>
      <RenameControl data-sound-display-name
                     :name="clip.displayName"
                     :can-write="can('sounds:write')"
                     :save="rename"
      />
    </Field>
    <div class="grid gap-4 md:grid-cols-2">
      <Field>
        <FieldLabel for="sound-edit-volume">
          {{ $t("dashboard.sounds.dialog.volume", { max: maxVolume }) }}
        </FieldLabel>
        <Input id="sound-edit-volume"
               v-model.number="form.defaultVolume"
               data-sound-volume
               type="number"
               min="0"
               :max="maxVolume"
               step="1"
        />
      </Field>
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="sound-edit-cooldown">{{ $t("dashboard.sounds.dialog.cooldown") }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.sounds.dialog.cooldownHelp") }}</FieldInfo>
        </div>
        <DurationInput id="sound-edit-cooldown"
                       v-model="form.cooldownSeconds"
                       bare="seconds"
                       data-sound-cooldown
        />
      </Field>
      <Field>
        <FieldLabel>{{ $t("dashboard.sounds.dialog.permission") }}</FieldLabel>
        <Select v-model="form.minPermissionLevel">
          <SelectTrigger
            :aria-label="$t('dashboard.sounds.dialog.permission')"
            data-sound-permission
            class="w-full"
          >
            <SelectValue>{{ roleLabel(form.minPermissionLevel) }}</SelectValue>
          </SelectTrigger>
          <SelectContent>
            <SelectItem v-for="level in rungNames" :key="level" :value="level">
              {{ roleLabel(level) }}
            </SelectItem>
          </SelectContent>
        </Select>
      </Field>
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="sound-edit-trigger">{{ $t("dashboard.sounds.dialog.trigger") }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.sounds.dialog.triggerHelp") }}</FieldInfo>
        </div>
        <Input id="sound-edit-trigger"
               v-model="form.triggerWord"
               data-sound-trigger
               autocomplete="off"
               :maxlength="maxTriggerLength"
        />
      </Field>
    </div>
  </ResourceEditor>
</template>

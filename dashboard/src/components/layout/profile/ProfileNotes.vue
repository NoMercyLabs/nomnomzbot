<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The notes the channel's moderators keep on a person, and a box to add one. Reading and writing are two
// separate rights; without the write right the box shows but is locked, so a note that cannot save is never typed.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import Edit from '~icons/nnz/edit';
import Trash2 from '~icons/nnz/trash';

import { useChannelAccess } from '@/api/access';
import { useAddNote, useDeleteNote, useUserNotes, type UserNote } from '@/api/people';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import { Button } from '@/components/ui/button';
import { Checkbox } from '@/components/ui/checkbox';
import { Field, FieldLabel } from '@/components/ui/field';
import { Textarea } from '@/components/ui/textarea';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useSaveFailure } from '@/composables/useSaveFailure';
import { personKey, type PersonRef } from '@/lib/person';
import { shortDate } from '@/lib/time';

import PlatformNotKnown from './PlatformNotKnown.vue';
import ProfileNoteEdit from './ProfileNoteEdit.vue';

const props = defineProps<{ who: PersonRef; name: string }>();

const { t, locale } = useI18n();
const { channelId } = useCurrentChannel();
const access = useChannelAccess(channelId);

const canRead = computed(() => access.can('moderation:usercontext:read'));
const canWrite = computed(() => access.can('moderation:note:write'));

const notes = useUserNotes(channelId, () =>
  canRead.value
    ? props.who
    : null);
const listState = usePanelState(notes, (list: UserNote[]) =>
  list.length === 0);
const state = computed(() =>
  canRead.value
    ? listState.value
    : 'empty');
const emptyText = computed(() =>
  canRead.value
    ? t('profile.notes.empty')
    : t('profile.notes.noAccess'));

const addNote = useAddNote(channelId);
const draft = ref('');
const pinned = ref(false);
const content = computed(() => draft.value.trim());

function byline(note: UserNote): string {
  const date = shortDate(note.createdAt, locale.value);
  const line = note.authorName
    ? t('profile.notes.by', { name: note.authorName, date })
    : date;

  return note.pinned
    ? t('profile.notes.pinned', { line })
    : line;
}

const { failure, clear, attempt } = useSaveFailure();

function emptyBox(): void {
  draft.value = '';
  pinned.value = false;
  clear();
}

// A note typed about one person never lands on the next one.
watch(() => personKey(props.who), emptyBox);

// The text stays in the box until the bot has it, so a refused note is not lost.
async function add(): Promise<void> {
  if (!content.value || addNote.isPending.value) return;

  const about = personKey(props.who);
  const note = {
    person: props.who,
    name: props.name,
    content: content.value,
    pinned: pinned.value,
  };
  const saved = await attempt(() => addNote.mutateAsync(note));

  if (personKey(props.who) !== about) {
    // Another person is open now; the error inbox holds the refusal.
    clear();

    return;
  }

  if (saved) {
    emptyBox();
  }
}

// The note a button acted on; Edit and Delete each open their own dialog for it.
const chosen = ref<UserNote | null>(null);
const editOpen = ref(false);
const deleteOpen = ref(false);
const deleteNote = useDeleteNote(channelId);

// A note with a number below zero is still on its way to the server.
function noteOff(note: UserNote): string | undefined {
  if (!canWrite.value)
    return t('profile.notes.noWrite');

  return Number(note.id) < 0
    ? t('common.off.waitForData')
    : undefined;
}

function editNote(note: UserNote): void {
  chosen.value = note;
  editOpen.value = true;
}

function askDelete(note: UserNote): void {
  chosen.value = note;
  deleteOpen.value = true;
}

function confirmDelete(): void {
  if (chosen.value) {
    deleteNote.mutate({
      person: props.who,
      name: props.name,
      noteId: Number(chosen.value.id),
    });
  }

  deleteOpen.value = false;
}
</script>

<template>
  <PanelCard
    data-slot="profile-notes"
    bare
    :title="$t('profile.notes.title')"
    :state="state"
    :empty-text="emptyText"
    :error-text="$t('profile.notes.error')"
    :error="notes.error.value"
    @retry="notes.refetch()"
  >
    <ul class="grid gap-3 text-sm">
      <li
        v-for="note in notes.data.value"
        :key="note.id"
        data-profile-note
        class="flex items-start gap-2"
      >
        <div class="grid min-w-0 flex-1 gap-0.5">
          <span class="wrap-anywhere">{{ note.content }}</span>
          <span class="flex flex-wrap items-center gap-x-2 text-xs text-muted-foreground">
            {{ byline(note) }}
            <PlatformNotKnown v-if="!note.platform" />
          </span>
        </div>
        <span class="flex shrink-0 items-center">
          <Button
            data-profile-note-edit
            type="button"
            variant="ghost"
            size="icon"
            :disabled-reason="noteOff(note)"
            :aria-label="$t('profile.notes.edit')"
            :title="$t('profile.notes.edit')"
            @click="editNote(note)"
          >
            <Edit class="size-5" aria-hidden="true" />
          </Button>
          <Button
            data-profile-note-delete
            type="button"
            variant="ghost"
            size="icon"
            :disabled-reason="noteOff(note)"
            :aria-label="$t('profile.notes.delete')"
            :title="$t('profile.notes.delete')"
            @click="askDelete(note)"
          >
            <Trash2 class="size-5" aria-hidden="true" />
          </Button>
        </span>
      </li>
    </ul>
    <ProfileNoteEdit v-model:open="editOpen" :who="who" :name="name" :note="chosen" />
    <ConfirmDialog
      v-model:open="deleteOpen"
      :title="$t('profile.notes.deleteTitle')"
      :description="chosen?.content"
      :action="$t('profile.notes.delete')"
      @confirm="confirmDelete"
    />

    <template #footer>
      <ReadOnlyScope
        :read-only="!canWrite"
        :reason="$t('profile.notes.noWrite')"
        class="grid w-full gap-2"
      >
        <Textarea
          v-model="draft"
          data-profile-note-input
          rows="2"
          class="min-h-16"
          :aria-label="$t('profile.notes.input')"
          :placeholder="$t('profile.notes.input')"
          :readonly="addNote.isPending.value"
          @keydown.enter.ctrl.prevent="add"
        />
        <InlineNotice v-if="failure" data-profile-note-error tone="error" compact>
          {{ failure }}
        </InlineNotice>
        <div class="flex items-center justify-between gap-2">
          <Field orientation="horizontal" class="w-auto">
            <Checkbox id="profile-note-pin" v-model="pinned" data-profile-note-pin />
            <FieldLabel for="profile-note-pin" class="font-normal">{{ $t('profile.notes.pin') }}</FieldLabel>
          </Field>
          <Button
            data-profile-note-add
            type="button"
            size="sm"
            :disabled="!canWrite"
            :loading="addNote.isPending.value"
            :disabled-reason="canWrite && !content ? $t('common.off.fillIn') : undefined"
            @click="add"
          >
            {{ $t('profile.notes.add') }}
          </Button>
        </div>
      </ReadOnlyScope>
    </template>
  </PanelCard>
</template>

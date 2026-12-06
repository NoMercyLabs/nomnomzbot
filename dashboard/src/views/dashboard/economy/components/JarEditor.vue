<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open savings jar beside the list. Its switch opens or closes the jar at once; the fields are a draft that
// Save sends. Another channel is invited from the foot.
import UserAdd from '~icons/nnz/user-add';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useUpdateSavingsJar, type SavingsJar, type SavingsJarChange } from '@/api/economy';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';

import { jarChange, jarForm, type JarForm } from '../economyForms';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import InviteDialog from './InviteDialog.vue';
import JarFields from './JarFields.vue';

const props = defineProps<{ jar: SavingsJar }>();

defineEmits<{ remove: [] }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const update = useUpdateSavingsJar(channelId);
const writable = computed<boolean>(() => can('economy:jars:update'));
const inviting = ref(false);

const send = (change: SavingsJarChange): Promise<void> =>
  update.mutateAsync({ jarId: props.jar.id, change });

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<JarForm>({
  saved: () => jarForm(props.jar),
  problem: (draft) =>
    draft.name.trim() === ''
      ? t('dashboard.economy.jars.dialog.nameRequired')
      : undefined,
  send: (draft) => send(jarChange(draft)),
});
</script>

<template>
  <ResourceEditor
    data-jar-editor
    :title="jar.name"
    :writable="writable"
    :deletable="can('economy:jars:delete')"
    :dirty-count="dirtyCount"
    :saving="update.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.economy.jars.confirmTitle', { name: jar.name })"
    :confirm-description="$t('dashboard.economy.jars.confirmBody')"
    :confirm-action="$t('dashboard.economy.jars.confirmAction')"
    @save="submit"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <template #actions>
      <LabeledSwitch
        action="economy:jars:update"
        :label="$t('dashboard.economy.jars.open')"
        :help="$t('dashboard.economy.jars.openHelp')"
        :model-value="jar.isOpen"
        @update:model-value="attempt(() => send({ isOpen: !jar.isOpen }))"
      />
    </template>
    <JarFields v-model:form="form" />
    <p class="text-sm text-muted-foreground">{{ $t('dashboard.economy.jars.notYet') }}</p>
    <template v-if="can('economy:jars:invite')" #extra>
      <Button type="button"
              variant="ghost"
              size="sm"
              data-jar-invite
              @click="inviting = true"
      >
        <UserAdd aria-hidden="true" />
        {{ $t('dashboard.economy.jars.invite.open') }}
      </Button>
    </template>
  </ResourceEditor>
  <InviteDialog v-model:open="inviting" :jar="jar" />
</template>

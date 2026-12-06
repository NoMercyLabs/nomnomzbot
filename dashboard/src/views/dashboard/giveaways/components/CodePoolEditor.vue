<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open code pool beside the list: its note, and a field that adds more codes. The API has no rename, and it
// never sends the codes back, so the field starts empty again after each save.
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useAddPoolCodes, fetchCodePoolBlastRadius, type CodePool } from '@/api/giveaways';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Textarea } from '@/components/ui/textarea';
import { useCan } from '@/composables/useCan';
import { useEditorForm } from '@/composables/useEditorForm';

import { codesFromText } from '../giveawayForm';
import { useGiveawayBlast } from '../useGiveawayBlast';

const props = defineProps<{ pool: CodePool }>();

defineEmits<{ remove: [] }>();

type CodesForm = { codes: string };

const { can } = useCan();
const { channelId } = useCurrentChannel();
const add = useAddPoolCodes(channelId);
const blastLines = useGiveawayBlast();

const { form, failure, dirtyCount, submit, discard } = useEditorForm<CodesForm>({
  saved: () => ({ codes: '' }),
  send: async (draft) => {
    const codes = codesFromText(draft.codes);

    if (codes.length > 0) {
      await add.mutateAsync({ poolId: props.pool.id, codes });
    }

    discard();
  },
});

async function countConsequences(): Promise<string[]> {
  return blastLines(await fetchCodePoolBlastRadius(props.pool.id));
}
</script>

<template>
  <ResourceEditor
    data-pool-editor
    :title="pool.name"
    :writable="can('giveaways:codes:write')"
    :deletable="can('giveaways:codes:write')"
    :dirty-count="dirtyCount"
    :saving="add.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.giveaways.pools.deleteTitle', { name: pool.name })"
    :confirm-description="$t('dashboard.giveaways.pools.deleteDescription')"
    :confirm-action="$t('dashboard.giveaways.pools.deleteAction')"
    :count-consequences="countConsequences"
    @save="submit"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <p v-if="pool.description" class="text-sm text-muted-foreground">{{ pool.description }}</p>
    <Field>
      <div class="flex items-center gap-1.5">
        <FieldLabel for="pool-add-codes">{{ $t("dashboard.giveaways.pools.addCodes") }}</FieldLabel>
        <FieldInfo>{{ $t("dashboard.giveaways.pools.dialog.codesHelp") }}</FieldInfo>
      </div>
      <Textarea id="pool-add-codes" v-model="form.codes" data-pool-add-codes />
    </Field>
  </ResourceEditor>
</template>

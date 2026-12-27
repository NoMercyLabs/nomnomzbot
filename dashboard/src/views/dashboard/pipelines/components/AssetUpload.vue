<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Adds a picture or video to the channel's files from the field that needs it, and picks it right away.
import Upload from '~icons/nnz/upload';
import { computed, ref, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';

import { useUploadAsset } from '@/api/assets';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { ensureWords } from '@/i18n';
import { errorText } from '@/lib/errors';
import { assetTitle, uniqueAssetName } from '@/views/dashboard/overlays/components/assetLink';

import { pipelineWords } from './stepWords';

void ensureWords(pipelineWords);

// `accept` narrows the files for a field that takes pictures only.
const props = withDefaults(
  defineProps<{ accept?: string }>(),
  { accept: 'image/*,video/mp4,video/webm' },
);
// The button names only the kinds the field takes.
const uploadKey = computed<string>(() =>
  props.accept === 'image/*'
    ? 'dashboard.pipelines.workbench.picker.uploadPicture'
    : 'dashboard.pipelines.workbench.picker.upload',
);

const emit = defineEmits<{ uploaded: [id: string] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const upload = useUploadAsset(channelId);
const problem = ref<string | null>(null);
const fileInput = useTemplateRef<HTMLInputElement>('fileInput');

async function uploadFile(event: Event): Promise<void> {
  const input = event.target as HTMLInputElement;
  const file = input.files?.[0];

  if (!file) return;

  problem.value = null;

  try {
    const saved = await upload.mutateAsync({
      file,
      name: uniqueAssetName(file.name),
      displayName: assetTitle(file.name),
    });

    emit('uploaded', saved.id);
  } catch (failure) {
    problem.value = errorText(failure, t);
  } finally {
    input.value = '';
  }
}
</script>

<template>
  <div class="flex flex-col items-start gap-1">
    <Button
      data-asset-upload
      type="button"
      variant="ghost"
      size="sm"
      :disabled="upload.isPending.value"
      @click="fileInput?.click()"
    >
      <Upload aria-hidden="true" />
      {{ $t(upload.isPending.value
        ? 'dashboard.pipelines.workbench.picker.uploading'
        : uploadKey) }}
    </Button>
    <input
      ref="fileInput"
      type="file"
      class="hidden"
      tabindex="-1"
      :accept="accept"
      :aria-label="$t(uploadKey)"
      @change="uploadFile"
    >
    <InlineNotice v-if="problem" tone="error" compact>{{ problem }}</InlineNotice>
  </div>
</template>

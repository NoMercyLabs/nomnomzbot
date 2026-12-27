<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A setting that links to an image or a sound: picked from the channel's files by name, with a look or a listen,
// or uploaded here. The setting keeps the plain file link, so the overlay reads it as before. A link to another
// site stays until another file is picked.
import Check from '~icons/nnz/check';
import ChevronDown from '~icons/nnz/chevron-down';
import Play from '~icons/nnz/play';
import Stop from '~icons/nnz/stop';
import Upload from '~icons/nnz/upload';
import { computed, onBeforeUnmount, ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useAssets, useUploadAsset } from '@/api/assets';
import CommandSearch from '@/components/layout/CommandSearch.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from '@/components/ui/command';
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover';
import { selectTriggerClass } from '@/components/ui/select';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { ensureWords } from '@/i18n';
import { errorText } from '@/lib/errors';
import {
  assetTitle,
  freeAssetName,
  withoutVersion,
  type AssetKind,
} from '@/views/dashboard/overlays/components/assetLink';
import { overlayWords } from '@/views/dashboard/overlays/words';

void ensureWords(overlayWords);

const props = defineProps<{
  value: string;
  kind: AssetKind;
  label: string;
}>();
const emit = defineEmits<{ update: [value: string] }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const assets = useAssets(channelId);
const upload = useUploadAsset(channelId);

const open = ref(false);
const search = ref('');
const problem = ref<string | null>(null);
const fileInput = useTemplateRef<HTMLInputElement>('fileInput');

const files = computed(() =>
  (assets.data.value ?? []).filter((asset) => asset.kind === props.kind));
const chosen = computed(() =>
  files.value.find((asset) => withoutVersion(asset.url) === withoutVersion(props.value)));
const shown = computed<string>(() =>
  chosen.value?.displayName ?? (props.value || t('dashboard.overlays.detail.settings.asset.none')));

function choose(link: string): void {
  open.value = false;
  search.value = '';
  problem.value = null;
  emit('update', withoutVersion(link));
}

async function uploadFile(event: Event): Promise<void> {
  const input = event.target as HTMLInputElement;
  const file = input.files?.[0];

  if (!file) return;

  open.value = false;

  if (!file.type.startsWith(`${props.kind}/`)) {
    problem.value = t(`dashboard.overlays.detail.settings.asset.wrong.${props.kind}`);

    return;
  }

  try {
    const taken = (assets.data.value ?? []).map((asset) => asset.name);
    const saved = await upload.mutateAsync({
      file,
      name: freeAssetName(file.name, taken),
      displayName: assetTitle(file.name),
    });

    choose(saved.url);
  } catch (failure) {
    problem.value = errorText(failure, t);
  } finally {
    input.value = '';
  }
}

const player = ref<HTMLAudioElement | null>(null);

function stop(): void {
  player.value?.pause();
  player.value = null;
}

async function listen(): Promise<void> {
  if (player.value)
    return stop();

  const audio = new Audio(props.value);

  audio.addEventListener('ended', stop);
  player.value = audio;

  try {
    await audio.play();
  } catch {
    // Stopping before the sound started also lands here; only a sound that is still wanted has failed.
    if (player.value !== audio) return;

    stop();
    problem.value = t('dashboard.overlays.detail.settings.asset.cannotPlay');
  }
}

watch(() => props.value, stop);
onBeforeUnmount(stop);
</script>

<template>
  <div class="flex min-w-0 flex-col gap-1">
    <div class="flex min-w-0 items-center gap-2">
      <img
        v-if="kind === 'image' && value"
        :src="value"
        alt=""
        class="size-9 flex-none rounded-xs bg-muted object-contain"
      >
      <Popover v-model:open="open">
        <PopoverTrigger as-child>
          <button
            type="button"
            role="combobox"
            data-size="default"
            :aria-expanded="open"
            :aria-label="`${label}: ${shown}`"
            :class="[selectTriggerClass, 'min-w-0 flex-1']"
            :disabled="upload.isPending.value"
          >
            <span class="truncate" :class="{ 'text-muted-foreground': !value }">
              {{ upload.isPending.value ? $t('dashboard.overlays.detail.settings.asset.uploading') : shown }}
            </span>
            <ChevronDown class="size-4 flex-none text-muted-foreground" aria-hidden="true" />
          </button>
        </PopoverTrigger>
        <PopoverContent align="start" class="w-(--reka-popover-trigger-width) min-w-80 p-0">
          <Command>
            <CommandSearch v-model="search">
              <CommandInput :placeholder="$t('dashboard.overlays.detail.settings.asset.find')" />
            </CommandSearch>
            <InlineNotice
              v-if="assets.isError.value"
              tone="error"
              :error="assets.error.value"
              compact
              class="px-3 py-2"
              :on-retry="() => assets.refetch()"
            >
              {{ $t('dashboard.overlays.detail.settings.asset.error') }}
            </InlineNotice>
            <p
              v-else-if="assets.isPending.value"
              role="status"
              class="m-0 px-3 py-2 text-sm text-muted-foreground"
            >
              {{ $t('common.targetPicker.loading') }}
            </p>
            <CommandList>
              <CommandEmpty v-if="!assets.isError.value && !assets.isPending.value">
                {{ $t('dashboard.overlays.detail.settings.asset.empty') }}
              </CommandEmpty>
              <CommandGroup>
                <CommandItem
                  v-for="asset in files"
                  :key="asset.id"
                  :data-asset-option="asset.name"
                  :value="`${asset.displayName} ${asset.name}`"
                  @select="choose(asset.url)"
                >
                  <img
                    v-if="kind === 'image'"
                    :src="asset.url"
                    alt=""
                    loading="lazy"
                    class="size-8 flex-none rounded-xs bg-muted object-contain"
                  >
                  <span class="min-w-0 flex-1 truncate">{{ asset.displayName }}</span>
                  <Check v-if="asset === chosen" aria-hidden="true" />
                </CommandItem>
                <CommandItem v-if="value && !search" data-asset-clear value="clear" @select="choose('')">
                  {{ $t('dashboard.overlays.detail.settings.asset.clear') }}
                </CommandItem>
              </CommandGroup>
            </CommandList>
          </Command>
          <div v-if="can('sounds:write')" class="border-t p-1">
            <Button
              data-asset-upload
              type="button"
              variant="ghost"
              class="w-full justify-start"
              @click="fileInput?.click()"
            >
              <Upload aria-hidden="true" />
              {{ $t('dashboard.overlays.detail.settings.asset.upload') }}
            </Button>
          </div>
        </PopoverContent>
      </Popover>
      <Button
        v-if="kind === 'audio' && value"
        data-asset-listen
        type="button"
        variant="outline"
        size="icon"
        class="flex-none"
        :aria-label="$t(`dashboard.overlays.detail.settings.asset.${player ? 'stop' : 'play'}`, { name: label })"
        @click="listen"
      >
        <Stop v-if="player" aria-hidden="true" />
        <Play v-else aria-hidden="true" />
      </Button>
      <input
        ref="fileInput"
        type="file"
        class="hidden"
        tabindex="-1"
        :accept="`${kind}/*`"
        :aria-label="$t('dashboard.overlays.detail.settings.asset.upload')"
        @change="uploadFile"
      >
    </div>
    <InlineNotice v-if="problem" tone="error" compact>{{ problem }}</InlineNotice>
  </div>
</template>

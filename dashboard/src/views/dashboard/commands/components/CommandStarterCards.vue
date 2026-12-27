<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Six starter commands for a channel with none. One click saves the card's command through the same create
// call as the New command dialog; the reply is plain text the streamer edits afterwards. Sorted by word.
// A card whose reply carries a link asks for the streamer's own link first: a command goes live at
// once, so it never carries a made-up one.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCreateCommand } from '@/api/commands';
import FormDialog from '@/components/layout/FormDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText } from '@/lib/errors';

const STARTERS = ['discord', 'hydrate', 'lurk', 'rules', 'schedule', 'socials'] as const;

type Starter = (typeof STARTERS)[number];

const LINKED: ReadonlySet<Starter> = new Set<Starter>(['discord', 'socials']);
// A web address with or without its scheme: a host with a dot, then anything without a space.
const WEB_ADDRESS = /^(https?:\/\/)?[^\s./]+(\.[^\s./]+)+(\/\S*)?$/i;

const emit = defineEmits<{ created: [name: string] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const create = useCreateCommand(channelId);
const error = ref<string | undefined>(undefined);

const asked = ref<Starter | undefined>(undefined);
const link = ref('');

function replyOf(name: Starter, address: string): string {
  return t(`dashboard.commands.starters.${name}.reply`, { link: address });
}

async function add(name: Starter, address: string): Promise<void> {
  error.value = undefined;

  try {
    await create.mutateAsync({
      name,
      tier: 'template',
      templateResponse: replyOf(name, address),
    });
  } catch (failure) {
    error.value = errorText(failure, t);

    return;
  }

  asked.value = undefined;
  emit('created', name);
}

function choose(name: Starter): void {
  if (!LINKED.has(name)) {
    void add(name, '');

    return;
  }

  error.value = undefined;
  link.value = '';
  asked.value = name;
}

function addWithLink(): void {
  const name = asked.value;

  if (name === undefined) return;

  const address = link.value.trim();

  if (!WEB_ADDRESS.test(address)) {
    error.value = t('dashboard.commands.starters.link.invalid');

    return;
  }

  void add(name, address);
}

function setAsked(open: boolean): void {
  if (open) return;

  asked.value = undefined;
  error.value = undefined;
}
</script>

<template>
  <section data-starter-cards class="flex flex-col gap-3 px-4 py-3">
    <p class="text-sm text-muted-foreground">{{ $t("dashboard.commands.starters.intro") }}</p>
    <ul class="grid gap-2 sm:grid-cols-2">
      <li v-for="name in STARTERS" :key="name" class="flex">
        <Button
          type="button"
          variant="outline"
          data-starter-card
          :data-starter-name="name"
          :loading="create.isPending.value && create.variables.value?.name === name"
          :disabled="create.isPending.value"
          class="h-auto! min-w-0 flex-1 flex-col items-start gap-1! whitespace-normal px-3! py-2 text-left"
          @click="choose(name)"
        >
          <span class="text-sm font-medium">{{ `!${name}` }}</span>
          <span class="text-xs font-normal text-muted-foreground">{{
            replyOf(name, t("dashboard.commands.starters.link.placeholder"))
          }}</span>
        </Button>
      </li>
    </ul>
    <InlineNotice v-if="error && !asked" tone="error" data-starter-error>{{ error }}</InlineNotice>
    <FormDialog
      :open="asked !== undefined"
      data-starter-link
      :title="t('dashboard.commands.starters.link.title', { name: asked ?? '' })"
      :description="t('dashboard.commands.starters.link.help')"
      :action="t('dashboard.commands.starters.link.action')"
      :pending="create.isPending.value"
      :error="error"
      class="sm:max-w-lg"
      @update:open="setAsked"
      @submit="addWithLink"
    >
      <Field>
        <FieldLabel for="starter-link">
          {{ $t("dashboard.commands.starters.link.label") }}
        </FieldLabel>
        <Input
          id="starter-link"
          v-model="link"
          data-starter-link-input
          inputmode="url"
          autocomplete="off"
          :maxlength="300"
        />
      </Field>
    </FormDialog>
  </section>
</template>

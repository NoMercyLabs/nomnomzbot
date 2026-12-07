<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One entry of the SDK reference in full: what it does, the code it puts in the file, its inputs and its result.
import { computed } from 'vue';
import { Button } from '@/components/ui/button';
import { plainCode, type SdkGroup } from './sdk-catalog';
import SdkFieldList from './SdkFieldList.vue';
import type { SdkItem } from './useSdkWords';

const props = defineProps<{ item: SdkItem }>();

const emit = defineEmits<{ insert: [snippet: string] }>();

const FIELD_HEADINGS = {
  events: 'data',
  actions: 'inputs',
  calls: 'inputs',
  settings: 'inputs',
  helpers: 'inputs',
  javascript: 'inputs',
} as const satisfies Record<SdkGroup, string>;

const isClass = computed<boolean>(() => props.item.snippet.startsWith('new '));
const fieldsHeading = computed<string>(() =>
  isClass.value
    ? 'members'
    : FIELD_HEADINGS[props.item.group]);
// A tab is eight wide in a browser; the editor's own is two.
const example = computed<string>(() => plainCode(props.item.snippet).replaceAll('\t', '  '));
const takesInputs = computed<boolean>(() => fieldsHeading.value === 'inputs');
</script>

<template>
  <article class="flex flex-col gap-4 px-2 pb-2" data-sdk-detail>
    <header class="flex flex-col gap-1">
      <p class="text-xs text-muted-foreground" data-sdk-kind>
        {{ $t(`codeEditor.sdk.groups.${item.group}.one`) }}
      </p>
      <h3 class="text-base font-medium wrap-anywhere">{{ item.title }}</h3>
      <p v-if="item.doc" class="text-sm text-muted-foreground">{{ item.doc }}</p>
    </header>
    <div class="flex flex-col gap-2">
      <pre
        class="rounded-md bg-muted p-3 font-mono text-xs whitespace-pre-wrap wrap-anywhere"
        data-sdk-example
      >{{ example }}</pre>
      <Button size="sm" variant="outline" data-sdk-insert @click="emit('insert', item.snippet)">
        {{ $t('codeEditor.sdk.insert') }}
      </Button>
      <template v-if="item.group === 'helpers'">
        <p class="text-sm text-muted-foreground">{{ $t('codeEditor.sdk.helperNote') }}</p>
        <Button size="sm" variant="ghost" data-sdk-insert-name @click="emit('insert', item.name)">
          {{ $t('codeEditor.sdk.insertName', { name: item.name }) }}
        </Button>
      </template>
    </div>
    <SdkFieldList
      v-if="item.fields.length > 0"
      :heading="$t(`codeEditor.sdk.${fieldsHeading}`)"
      :fields="item.fields"
      :show-optional="takesInputs"
    />
    <section v-if="item.result && item.result !== 'void'" class="flex flex-col gap-2">
      <h4 class="text-xs font-medium text-muted-foreground">{{ $t('codeEditor.sdk.result') }}</h4>
      <p class="font-mono text-xs wrap-anywhere text-(--syntax-type)">{{ item.result }}</p>
    </section>
    <SdkFieldList
      v-if="item.resultFields.length > 0"
      :heading="$t('codeEditor.sdk.resultParts')"
      :fields="item.resultFields"
    />
  </article>
</template>

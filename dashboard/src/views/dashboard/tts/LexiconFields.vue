<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fields of a pronunciation rule, shared by the Add dialog and the editor. `idPrefix` keeps their ids apart
// while both are on screen.
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';

import { matchKinds, type LexiconForm } from './lexiconForm';

defineProps<{ idPrefix: string }>();

const form = defineModel<LexiconForm>('form', { required: true });
</script>

<template>
  <Field>
    <FieldLabel :for="`${idPrefix}-phrase`">{{ $t('dashboard.tts.lexicon.phrase') }}</FieldLabel>
    <Input :id="`${idPrefix}-phrase`"
           v-model="form.phrase"
           maxlength="100"
           autocomplete="off"
           required
    />
  </Field>
  <Field>
    <FieldLabel :for="`${idPrefix}-replacement`">
      {{ $t('dashboard.tts.lexicon.replacement') }}
    </FieldLabel>
    <Input
      :id="`${idPrefix}-replacement`"
      v-model="form.replacement"
      maxlength="200"
      autocomplete="off"
      required
    />
  </Field>
  <Field>
    <div class="flex items-center gap-1.5">
      <FieldLabel :for="`${idPrefix}-ipa`">{{ $t('dashboard.tts.lexicon.ipa') }}</FieldLabel>
      <FieldInfo>{{ $t('dashboard.tts.lexicon.ipaHelp') }}</FieldInfo>
    </div>
    <Input :id="`${idPrefix}-ipa`" v-model="form.ipa" maxlength="200" autocomplete="off" />
  </Field>
  <Field>
    <FieldLabel :for="`${idPrefix}-match-kind`">
      {{ $t('dashboard.tts.lexicon.matchKind') }}
    </FieldLabel>
    <Select v-model="form.matchKind">
      <SelectTrigger :id="`${idPrefix}-match-kind`" class="w-full">
        <SelectValue />
      </SelectTrigger>
      <SelectContent position="popper">
        <SelectItem v-for="kind in matchKinds" :key="kind" :value="kind">
          {{ $t(`dashboard.tts.lexicon.kind.${kind}`) }}
        </SelectItem>
      </SelectContent>
    </Select>
  </Field>
</template>

<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Connect a server: a one-time code to pass on, and the wait until the other server used it. The page keeps this
// part while the dialog is closed, so a code that is out keeps waiting, and opening again shows the same code.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  connectionCodeMs,
  connectionEnded,
  useServerConnectionProgress,
  useStartServerConnection,
  type FederationServer,
  type ServerConnectionStart,
} from '@/api/federationPeers';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import Countdown from '@/components/layout/Countdown.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LoadingLine from '@/components/layout/LoadingLine.vue';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogTitle,
} from '@/components/ui/dialog';

import KeyFingerprint from './KeyFingerprint.vue';
import { connectErrorText } from './serverWords';

const open = defineModel<boolean>('open', { required: true });
const emit = defineEmits<{ connected: [server: FederationServer] }>();

const { t } = useI18n();
const start = useStartServerConnection();

const offer = ref<ServerConnectionStart | null>(null);
const endsAt = ref(0);
// The clock ran out. The bot is still asked once more, because the other server can join in the last second.
const late = ref(false);
// The bot said that this code will not connect any more, and why when it is not just too old.
const over = ref(false);
const refusal = ref<string | undefined>(undefined);

const waitingFor = computed(() =>
  over.value
    ? null
    : offer.value?.handshakeCode ?? null);
const progress = useServerConnectionProgress(waitingFor);

const startFailure = computed(() =>
  start.error.value === null
    ? undefined
    : connectErrorText(start.error.value, t));

function newCode(): void {
  if (start.isPending.value) return;

  offer.value = null;
  late.value = false;
  over.value = false;
  refusal.value = undefined;

  start.mutate(undefined, {
    onSuccess: (made) => {
      offer.value = made;
      endsAt.value = Date.now() + connectionCodeMs;
    },
  });
}

watch(open, (shown) => {
  if (shown && (offer.value === null || late.value || over.value)) {
    newCode();
  }
});

watch(progress.data, (answer) => {
  if (answer?.status !== 'complete' || !answer.peer) return;

  offer.value = null;
  open.value = false;
  emit('connected', answer.peer.peer);
});

watch(progress.error, (error) => {
  if (!connectionEnded(error)) return;

  over.value = true;

  refusal.value = error.status === 404
    ? undefined
    : connectErrorText(error, t);
});
</script>

<template>
  <Dialog v-model:open="open">
    <DialogContent
      data-connect-dialog
      :show-close-button="false"
      class="max-h-[90vh] overflow-y-auto sm:max-w-115"
    >
      <DialogTitle class="text-lg font-semibold">
        {{ $t('dashboard.settings.federation.servers.connect.title') }}
      </DialogTitle>
      <DialogDescription class="text-sm text-pretty text-muted-foreground">
        {{ $t('dashboard.settings.federation.servers.connect.description') }}
      </DialogDescription>

      <InlineNotice v-if="startFailure" tone="error" data-connect-failed @retry="newCode">
        {{ startFailure }}
      </InlineNotice>
      <InlineNotice v-else-if="late || over" tone="warning" data-connect-over>
        {{ refusal ?? $t('dashboard.settings.federation.servers.connect.over') }}
        <template #action>
          <Button data-connect-again @click="newCode">
            {{ $t('dashboard.settings.federation.servers.connect.again') }}
          </Button>
        </template>
      </InlineNotice>
      <div v-else-if="offer" class="grid gap-4">
        <div class="grid justify-items-center gap-2 text-center">
          <code data-connect-code class="font-mono text-3xl font-semibold tracking-widest select-all">{{ offer.userCode }}</code>
          <p class="m-0 text-sm text-muted-foreground">
            {{ $t('dashboard.settings.federation.servers.connect.once') }}
            <Countdown
              :target="endsAt"
              :label="$t('dashboard.settings.federation.servers.connect.timeLeft')"
              @zero="late = true"
            />
          </p>
        </div>
        <CopyLinkButton
          code
          main
          :url="offer.userCode"
          :label="$t('dashboard.settings.federation.servers.connect.copy')"
        />
        <KeyFingerprint
          :label="$t('dashboard.settings.federation.servers.ownFingerprint')"
          :value="offer.fingerprint"
        />
        <LoadingLine>{{ $t('dashboard.settings.federation.servers.connect.waiting') }}</LoadingLine>
      </div>
      <LoadingLine v-else>{{ $t('dashboard.settings.federation.servers.connect.making') }}</LoadingLine>

      <DialogFooter>
        <DialogClose as-child>
          <Button variant="outline">{{ $t('common.close') }}</Button>
        </DialogClose>
      </DialogFooter>
    </DialogContent>
  </Dialog>
</template>

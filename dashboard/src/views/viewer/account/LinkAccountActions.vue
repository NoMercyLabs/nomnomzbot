<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Linking another sign-in to the person's own account. A redirect provider leaves the page and comes back with
// the outcome in the address; a code provider shows the code here and waits for the approval.
import { useQuery, useQueryClient } from '@tanstack/vue-query';
import { computed, ref, watch } from 'vue';
import { useRoute } from 'vue-router';

import { ApiError } from '@/api/errors';
import { deviceApprovalQuery, providersQuery, type DeviceCode, type LoginProvider } from '@/api/signIn';
import { myIdentitiesKey, pollLink, useStartLink, type LinkStart } from '@/api/viewerAccount';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { describeError } from '@/lib/errors';

type Outcome = 'linked' | 'expired' | 'denied' | 'taken' | 'failed';
type Pending = { provider: string; code: DeviceCode };

const linkPoller = { scope: 'link-device', poll: pollLink };
const takenCodes: ReadonlySet<string> = new Set(['IDENTITY_ALREADY_LINKED', 'PROVIDER_ALREADY_LINKED']);

const props = defineProps<{ linked: string[] }>();

const route = useRoute();
const queries = useQueryClient();
const providers = useQuery(providersQuery);
const start = useStartLink();
const pending = ref<Pending | null>(null);

// Twitch is the sign-in the account started with; the bot refuses to link it a second time.
const offered = computed<LoginProvider[]>(() =>
  (providers.data.value ?? []).filter((provider) =>
    provider.enabled && provider.key !== 'twitch' && !props.linked.includes(provider.key)));

const site = computed(() =>
  pending.value
    ? new URL(pending.value.code.verificationUri).host
    : '');

const approval = useQuery(computed(() =>
  deviceApprovalQuery(pending.value?.provider ?? '', pending.value?.code ?? null, linkPoller)));

function fromAddress(hash: string): Outcome | null {
  if (hash.startsWith('#linked='))
    return 'linked';

  if (!hash.startsWith('#link_error='))
    return null;

  return takenCodes.has(hash.slice('#link_error='.length))
    ? 'taken'
    : 'failed';
}

function fromApproval(): Outcome | null {
  if (approval.isError.value) {
    const error = approval.error.value;

    return error instanceof ApiError && error.status === 409
      ? 'taken'
      : 'failed';
  }

  switch (approval.data.value?.status) {
    case 'authorized':
      return 'linked';
    case 'expired':
      return 'expired';
    case 'denied':
      return 'denied';
    case 'error':
      return 'failed';
    default:
      return null;
  }
}

const outcome = computed<Outcome | null>(() =>
  pending.value
    ? fromApproval()
    : fromAddress(route.hash));

const waiting = computed(() => pending.value !== null && outcome.value === null);

watch(outcome, async (now) => {
  if (now === 'linked') {
    await queries.invalidateQueries({ queryKey: myIdentitiesKey() });
  }
});

function isDeviceCode(answer: LinkStart): answer is LinkStart & DeviceCode {
  return Boolean(answer.deviceCode && answer.userCode && answer.verificationUri);
}

function link(provider: string): void {
  pending.value = null;

  start.mutate({ provider, returnTo: route.path }, {
    onSuccess: (answer) => {
      if (answer.authorizeUrl) {
        window.location.assign(answer.authorizeUrl);
      } else if (isDeviceCode(answer)) {
        pending.value = { provider, code: answer };
      }
    },
  });
}
</script>

<template>
  <div class="flex flex-col gap-3">
    <InlineNotice
      v-if="outcome"
      :tone="outcome === 'linked' ? 'success' : 'error'"
      data-link-outcome
    >
      {{ $t(`viewer.account.accounts.link.${outcome}`) }}
    </InlineNotice>

    <InlineNotice
      v-if="providers.isError.value"
      tone="error"
      data-link-providers-failed
      @retry="providers.refetch()"
    >
      {{ describeError(providers.error.value, $t) }}
    </InlineNotice>

    <div v-if="waiting && pending" class="flex flex-col gap-3" data-link-code>
      <p class="text-sm">{{ $t('viewer.account.accounts.link.instruction', { site }) }}</p>
      <p
        class="rounded-md border border-border bg-muted py-3 text-center font-mono text-2xl font-semibold tracking-widest select-all"
        :aria-label="$t('viewer.account.accounts.link.codeLabel')"
      >
        {{ pending.code.userCode }}
      </p>
      <Button as="a"
              :href="pending.code.verificationUri"
              target="_blank"
              rel="noopener"
      >
        {{ $t('viewer.account.accounts.link.open', { site }) }}
      </Button>
      <p class="text-sm text-muted-foreground" role="status">
        {{ $t('viewer.account.accounts.link.waiting') }}
      </p>
      <Button variant="ghost" @click="pending = null">
        {{ $t('viewer.account.accounts.link.cancel') }}
      </Button>
    </div>

    <div v-else-if="offered.length > 0" class="flex flex-wrap gap-2">
      <Button
        v-for="provider in offered"
        :key="provider.key"
        variant="outline"
        size="sm"
        :disabled="start.isPending.value"
        :loading="start.isPending.value && start.variables.value?.provider === provider.key"
        :data-link-provider="provider.key"
        @click="link(provider.key)"
      >
        {{ $t('viewer.account.accounts.link.action', { provider: provider.displayName }) }}
      </Button>
    </div>
  </div>
</template>

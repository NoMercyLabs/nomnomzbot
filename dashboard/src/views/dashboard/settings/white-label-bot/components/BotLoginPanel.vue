<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The device login of the channel's own bot: show the code, send the person to Twitch to approve it as the
// bot account, and poll until Twitch answers. The poll steps back when Twitch asks for it (slow_down).
// The other way in is the Twitch page in its own window; the channel's bot status tells when that one is done.
import { useIntervalFn, useWindowFocus } from '@vueuse/core';
import { computed, onMounted, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { ApiError } from '@/api/errors';
import { useBotStatus } from '@/api/home';
import {
  isBotLoginWaiting,
  usePollBotLogin,
  useStartBotBrowserLogin,
  useStartBotLogin,
} from '@/api/whiteLabelBot';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { lookup, oneOf } from '@/lib/array';
import { openOAuthPopup, type OAuthOutcome } from '@/lib/oauthPopup';

const slowDownMs = 5000;
const statusMs = 3000;
const outcomes = ['expired', 'denied', 'error'] as const;
const words = 'dashboard.settings.whiteLabelBot.login';

// The refusals that need another account or another plan; each has its own words.
const refusals = {
  BOT_IS_STREAMER: 'ownAccount',
  SYSTEM_BOT_NOT_ALLOWED: 'sharedBot',
  NOT_ENTITLED: 'plan',
} as const satisfies Record<string, string>;

const emit = defineEmits<{ cancel: []; connected: [] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const start = useStartBotLogin(channelId);
const poll = usePollBotLogin(channelId);
const browserLogin = useStartBotBrowserLogin(channelId);
const status = useBotStatus(channelId);
const focused = useWindowFocus();

const intervalMs = ref(5000);
const outcome = ref<string | null>(null);
const refusedCode = ref<string>();
const finished = ref(false);

const code = computed(() => start.data.value ?? null);
const site = computed(() =>
  code.value
    ? new URL(code.value.verificationUri).host
    : '');
// With its path, because a person may type it over in a private window.
const codePage = computed(() =>
  code.value
    ? `${site.value}${new URL(code.value.verificationUri).pathname}`
    : '');
const failed = computed(() => start.isError.value || outcome.value !== null);
const refusal = computed(() => lookup(refusals, refusedCode.value));
const failureKey = computed(() => {
  if (refusal.value !== undefined)
    return `${words}.refused.${refusal.value}`;

  return `${words}.${oneOf(outcomes, outcome.value ?? undefined) ?? 'error'}`;
});

// The login of the bot the channel has now: undefined while unknown, null when it has none.
const ownLogin = computed<string | null | undefined>(() => {
  if (status.data.value === undefined)
    return undefined;

  const bot = status.data.value;

  return bot?.connected === true && bot.usesSharedBot !== true
    ? bot.login ?? null
    : null;
});

const timer = useIntervalFn(checkApproval, intervalMs, { immediate: false });
const statusTimer = useIntervalFn(() => status.refetch(), statusMs, { immediate: false });

function finish(): void {
  if (finished.value) return;

  finished.value = true;
  timer.pause();
  statusTimer.pause();
  emit('connected');
}

function stopWith(reason: string, errorCode?: string | null): void {
  timer.pause();
  statusTimer.pause();
  refusedCode.value = errorCode ?? undefined;
  outcome.value = reason;
}

async function checkApproval(): Promise<void> {
  const deviceCode = code.value?.deviceCode;

  if (deviceCode === undefined || poll.isPending.value) return;

  const result = await poll.mutateAsync(deviceCode).catch(() => null);
  const answer = result?.status ?? 'error';

  if (answer === 'slow_down') {
    intervalMs.value += slowDownMs;
  }

  if (isBotLoginWaiting(answer)) return;

  if (answer === 'authorized') {
    finish();

    return;
  }

  stopWith(answer, result?.errorCode);
}

async function begin(): Promise<void> {
  outcome.value = null;
  refusedCode.value = undefined;
  timer.pause();

  const started = await start.mutateAsync().catch((error: Error) => {
    stopWith('error', error instanceof ApiError
      ? error.serverCode
      : undefined);

    return null;
  });

  if (started === null) return;

  intervalMs.value = Number(started.interval) * 1000;
  timer.resume();
}

function browserSettled({ error, code: errorCode }: OAuthOutcome): void {
  if (error !== null) {
    stopWith('error', errorCode);
  }

  void status.refetch();
}

function openBrowserLogin(): void {
  browserLogin.mutate(undefined, {
    onSuccess: (started) => {
      if (openOAuthPopup(started.authorizeUrl, browserSettled)) {
        statusTimer.resume();

        return;
      }

      toast.error(t('dashboard.settings.whiteLabelBot.browserBlocked'));
    },
    onError: (error: Error) =>
      toast.error(
        error instanceof ApiError
          ? t(error.messageKey)
          : t('dashboard.settings.whiteLabelBot.browserFailed'),
      ),
  });
}

watch(ownLogin, (now, before) => {
  if (before !== undefined && now) {
    finish();
  }
});

// The person comes back from the Twitch window: look at once instead of at the next tick.
watch(focused, (isFocused) => {
  if (isFocused && statusTimer.isActive.value) {
    void status.refetch();
  }
});

onMounted(begin);
</script>

<template>
  <div class="flex flex-col gap-3 p-3" data-slot="bot-login">
    <template v-if="!failed">
      <p v-if="!code" class="text-sm text-muted-foreground" role="status">
        {{ $t('dashboard.settings.whiteLabelBot.login.starting') }}
      </p>
      <template v-else>
        <p class="text-sm text-balance">
          {{ $t('dashboard.settings.whiteLabelBot.login.instruction', { site: codePage }) }}
        </p>
        <p
          class="rounded-md border border-border bg-muted py-3 text-center font-mono text-2xl font-semibold tracking-widest select-all"
          :aria-label="$t('dashboard.settings.whiteLabelBot.login.codeLabel')"
        >
          {{ code.userCode }}
        </p>
        <p class="text-sm text-pretty text-muted-foreground">
          {{ $t('dashboard.settings.whiteLabelBot.login.botAccountHint') }}
        </p>
        <div class="flex flex-wrap items-center gap-2">
          <Button as="a"
                  :href="code.verificationUri"
                  target="_blank"
                  rel="noopener"
          >
            {{ $t('dashboard.settings.whiteLabelBot.login.open', { site }) }}
          </Button>
          <CopyLinkButton :url="code.verificationUri" :label="$t('common.copyLink')" />
          <Button variant="ghost" @click="emit('cancel')">
            {{ $t('dashboard.settings.whiteLabelBot.login.cancel') }}
          </Button>
        </div>
        <p class="text-sm text-muted-foreground" role="status">
          {{ $t('dashboard.settings.whiteLabelBot.login.waiting') }}
        </p>
        <div class="flex flex-wrap items-center gap-x-3 gap-y-2 border-t border-border pt-3">
          <p class="min-w-0 flex-1 basis-56 text-sm text-balance text-muted-foreground">
            {{ $t('dashboard.settings.whiteLabelBot.browser.description') }}
          </p>
          <Button
            variant="outline"
            :disabled="browserLogin.isPending.value"
            @click="openBrowserLogin"
          >
            {{ $t('dashboard.settings.whiteLabelBot.browser.action') }}
          </Button>
        </div>
      </template>
    </template>
    <template v-else>
      <div class="flex flex-col gap-1 text-sm text-pretty" role="alert">
        <p class="font-medium">{{ $t(`${failureKey}.cause`) }}</p>
        <p class="text-muted-foreground">{{ $t(`${failureKey}.next`) }}</p>
      </div>
      <div class="flex flex-wrap items-center gap-2">
        <Button v-if="refusal !== 'plan'" @click="begin">
          {{ $t('dashboard.settings.whiteLabelBot.login.again') }}
        </Button>
        <Button variant="ghost" @click="emit('cancel')">
          {{ $t('dashboard.settings.whiteLabelBot.login.cancel') }}
        </Button>
      </div>
    </template>
  </div>
</template>

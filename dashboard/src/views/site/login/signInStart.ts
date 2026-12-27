// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

import { useEventListener, useLocalStorage } from '@vueuse/core';
import { computed, ref } from 'vue';
import type { LocationQueryValue } from 'vue-router';

import { activeBot } from '@/api/activeBot';
import { signInUrl, type LoginProvider, type LoginRole } from '@/api/signIn';
import { servedOrigin } from '@/lib/botAddress';

export interface SignInAsk {
  returnTo: string;
  role: LoginRole;
  // Joins the new sign-in to the person who is signed in now.
  link?: boolean;
}

export interface SignInStart extends SignInAsk {
  provider: string;
}

const startKey = 'nnz.signIn.start';

// The platform sends back a bare error address, so the tab keeps what the sign-in was for.
export function rememberStart(start: SignInStart): void {
  sessionStorage.setItem(startKey, JSON.stringify(start));
}

export function rememberedStart(): SignInStart | null {
  const kept = sessionStorage.getItem(startKey);

  return kept === null
    ? null
    : JSON.parse(kept) as SignInStart;
}

export function takeStart(): SignInStart | null {
  const start = rememberedStart();

  sessionStorage.removeItem(startKey);

  return start;
}

const refusals = [
  'refused',
  'blocked',
  'expired',
  'not_set_up',
  'failed',
  'two_accounts',
] as const;

export type Refusal = (typeof refusals)[number];

type QueryValue = LocationQueryValue | LocationQueryValue[] | undefined;

// The code in /login?error=. A code this client does not know still is a failed sign-in.
export function refusalOf(code: QueryValue): Refusal | null {
  if (code === undefined)
    return null;

  return refusals.find((known) => known === code) ?? 'failed';
}

const lastUsedKey = 'nnz.login.platform';

export function useLastPlatform() {
  return useLocalStorage<string>(lastUsedKey, '');
}

// Starts a sign-in the way this page can: the browser leaves for the platform, or the page shows a code.
export function useSignInStart() {
  const lastPlatform = useLastPlatform();
  // A browser sign-in comes back to the bot's own site, so for another bot this page uses a code.
  // Platforms return only to https or localhost (a secure context), so a plain http network address uses one too.
  const otherBot = computed(() => activeBot.value !== servedOrigin);
  const codeOnly = computed(() => otherBot.value || !window.isSecureContext);
  // The platform the browser is leaving for. It locks every button, so a second press starts nothing.
  const leaving = ref<string | null>(null);

  // Back from the platform restores this page from memory; it must not stay locked.
  useEventListener(window, 'pageshow', () => {
    leaving.value = null;
  });

  function needsCode(provider: LoginProvider): boolean {
    return codeOnly.value || provider.flows.every((flow) => flow === 'device_code');
  }

  function remember(provider: LoginProvider, ask: SignInAsk): void {
    rememberStart({ ...ask, provider: provider.key });
    lastPlatform.value = provider.key;
  }

  function start(provider: LoginProvider, ask: SignInAsk): 'code' | 'browser' {
    if (leaving.value !== null)
      return 'browser';

    remember(provider, ask);

    if (needsCode(provider))
      return 'code';

    leaving.value = provider.key;

    window.location.assign(
      signInUrl(provider.key, ask.returnTo, ask.role, { link: ask.link }),
    );

    return 'browser';
  }

  return {
    codeOnly,
    leaving,
    needsCode,
    otherBot,
    remember,
    start,
  };
}

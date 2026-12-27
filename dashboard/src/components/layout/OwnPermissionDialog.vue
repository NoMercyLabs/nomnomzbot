<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one question for a missing Twitch permission of the person: what is needed and why, one button to Twitch,
// and back to the same page. "Not now" only closes it; the rest of the page keeps working.
import { computed } from 'vue';
import { useRoute } from 'vue-router';

import { signInUrl, type LoginRole } from '@/api/signIn';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import { askedPermission, keepTypedWork } from '@/composables/ownPermission';
import { rememberStart } from '@/views/site/login/signInStart';

// Why each permission is needed: the last part of ownPermission.why.<key>.
const reasons = new Map<string, string>([
  ['user:write:chat', 'send'],
  ['user:read:chat', 'read'],
  ['user:read:emotes', 'emotes'],
  ['moderator:manage:banned_users', 'ban'],
  ['moderator:manage:chat_messages', 'delete'],
  ['moderator:manage:warnings', 'warn'],
  ['moderator:manage:suspicious_users', 'suspicious'],
  ['moderator:read:blocked_terms', 'blockedTerms'],
  ['moderator:manage:blocked_terms', 'blockedTerms'],
  ['moderator:read:shield_mode', 'shield'],
  ['moderator:manage:shield_mode', 'shield'],
  ['moderator:read:unban_requests', 'unbanRequests'],
  ['moderator:manage:unban_requests', 'unbanRequests'],
]);

const viewerPermissions = new Set(['user:read:chat', 'user:write:chat', 'user:read:emotes']);

const route = useRoute();
// The closing dialog keeps its sentence until it is gone.
const reason = computed<string>((shown) =>
  askedPermission.value === null
    ? shown ?? 'other'
    : reasons.get(askedPermission.value) ?? 'other');

// A viewer page asks for chat only; everywhere else one yes covers all moderator actions.
function roleFor(permission: string): LoginRole {
  const inViewerPages = route.path.startsWith('/me/');

  return inViewerPages && viewerPermissions.has(permission)
    ? 'viewer'
    : 'moderator';
}

function openTwitch(): void {
  if (askedPermission.value === null) return;

  const role = roleFor(askedPermission.value);
  const returnTo = route.fullPath;

  keepTypedWork();

  rememberStart({
    provider: 'twitch',
    returnTo,
    role,
  });

  askedPermission.value = null;
  window.location.assign(signInUrl('twitch', returnTo, role));
}
</script>

<template>
  <ConfirmDialog
    :open="askedPermission !== null"
    tone="default"
    :title="$t('ownPermission.title')"
    :description="$t(`ownPermission.why.${reason}`)"
    :action="$t('ownPermission.open')"
    :cancel="$t('ownPermission.notNow')"
    @update:open="askedPermission = null"
    @confirm="openTwitch"
  />
</template>

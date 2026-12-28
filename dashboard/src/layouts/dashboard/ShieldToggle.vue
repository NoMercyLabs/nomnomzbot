<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Shield mode is a one-tap write to the live channel. A phone-sized thumb hits it by mistake, so below md
// a tap asks first and names the effect; a wide screen keeps the one tap.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import Shield from '~icons/nnz/shield';
import ShieldCheck from '~icons/nnz/shield-check';

import { useSetShieldMode, useShieldMode } from '@/api/shield';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import { Button } from '@/components/ui/button';
import { Toggle } from '@/components/ui/toggle';
import { useCan, useChannelIdWhen } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useNarrowScreen } from '@/composables/useLayout';
import { askForPermission } from '@/composables/ownPermission';
import { useShortcut } from '@/composables/useShortcut';
import { ownPermissionOf } from '@/lib/errors';

const { t } = useI18n();
const { channelId, current } = useCurrentChannel();
const { can } = useCan();
const shield = useShieldMode(useChannelIdWhen('moderation:shieldmode:read'));
const setShield = useSetShieldMode(channelId);
const missing = computed(() =>
  ownPermissionOf(shield.error.value));
// The state was never read and the read failed. A later failed refresh keeps the last known state on screen.
const unread = computed(() => shield.data.value === undefined && shield.error.value !== null);
const loading = computed(() => shield.data.value === undefined);
const narrow = useNarrowScreen();
const asking = ref(false);
const wanted = ref(false);

function change(on: boolean): void {
  if (!narrow.value) {
    setShield.mutate(on);

    return;
  }

  wanted.value = on;
  asking.value = true;
}

// The shortcut works only while the toggle itself is on screen, so it never writes where the button hides.
useShortcut({
  key: 's',
  mod: true,
  shift: true,
  label: 'common.shortcuts.shield',
  inFields: true,
}, (): void => {
  if (shield.data.value === undefined || !can('moderation:shieldmode:write')) return;

  change(!shield.data.value);
});

function confirm(): void {
  setShield.mutate(wanted.value);
  asking.value = false;
}
</script>

<template>
  <!-- The state comes from Twitch. Until it is known the button keeps its place, unseen and unusable. -->
  <Toggle
    v-if="!unread && can('moderation:shieldmode:write')"
    variant="danger"
    data-slot="shield-toggle"
    class="@max-md:button-icon-only"
    :class="{ invisible: loading }"
    :model-value="shield.data.value ?? false"
    :disabled="loading || setShield.isPending.value"
    :title="t('frame.shield.for', { channel: current?.displayName ?? '' })"
    @update:model-value="change"
  >
    <ShieldCheck v-if="shield.data.value" class="size-5" aria-hidden="true" />
    <Shield v-else class="size-5" aria-hidden="true" />
    <!-- On a phone-wide pane only the icon shows; the words stay as its accessible name. -->
    <span>{{
      shield.data.value ? t('frame.shield.on') : t('frame.shield.off')
    }}</span>
  </Toggle>
  <!-- Without the person's own permission the state cannot be read, and the button asks for it. -->
  <Button
    v-else-if="missing && can('moderation:shieldmode:write')"
    type="button"
    variant="outline"
    class="@max-md:button-icon-only"
    data-give-permission
    :title="t('frame.shield.for', { channel: current?.displayName ?? '' })"
    @click="askForPermission(missing)"
  >
    <Shield class="size-5" aria-hidden="true" />
    <span>{{ t('frame.shield.allow') }}</span>
  </Button>
  <!-- Any other failed read says what to do about it, instead of the button just being gone. -->
  <Button
    v-else-if="unread && can('moderation:shieldmode:write')"
    type="button"
    variant="outline"
    class="@max-md:button-icon-only"
    data-shield-retry
    :title="t('frame.shield.unread')"
    @click="shield.refetch()"
  >
    <Shield class="size-5 text-warning" aria-hidden="true" />
    <span>{{ t('frame.shield.retry') }}</span>
  </Button>
  <ConfirmDialog
    v-model:open="asking"
    :title="t(wanted ? 'frame.shield.confirmOn' : 'frame.shield.confirmOff', { channel: current?.displayName ?? '' })"
    :description="t(wanted ? 'frame.shield.effectOn' : 'frame.shield.effectOff')"
    :action="wanted ? t('frame.shield.turnOn') : t('frame.shield.turnOff')"
    :pending="setShield.isPending.value"
    @confirm="confirm"
  />
</template>

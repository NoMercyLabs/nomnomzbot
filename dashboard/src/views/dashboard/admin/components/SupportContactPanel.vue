<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The page people of a suspended channel are sent to when they need the platform. One address for the whole
// platform; an empty field clears it.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useSaveSupportContact, useSupportContact } from '@/api/adminTenants';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Input } from '@/components/ui/input';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { errorText } from '@/lib/errors';

const { t } = useI18n();
const { can } = usePlatformCan();

const contact = useSupportContact();
const save = useSaveSupportContact();
const state = usePanelState(contact);

const writable = computed<boolean>(() => can('tenant:suspend'));

const {
  draft,
  dirty,
  submit,
  discard,
} = useSettingsDraft<{ url: string }>({
  saved: () => ({ url: contact.data.value?.url ?? '' }),
  writable: () => writable.value,
  send: async (form) => {
    await save.mutateAsync(form.url.trim());
    toast.success(t('dashboard.admin.supportContact.saved'));
  },
  refused: (error) => {
    toast.error(errorText(error, t));
  },
});
</script>

<template>
  <PanelCard
    data-view="support-contact"
    pad
    :title="t('dashboard.admin.supportContact.title')"
    :description="t('dashboard.admin.supportContact.description')"
    :state="state"
    :error="contact.error.value"
    :error-text="t('dashboard.admin.supportContact.loadFailed')"
    @retry="contact.refetch()"
  >
    <form id="support-contact-form" class="flex gap-2" @submit.prevent="submit">
      <Input
        v-model="draft.url"
        data-support-url
        type="url"
        :disabled="!writable"
        :aria-label="t('dashboard.admin.supportContact.label')"
        :placeholder="t('dashboard.admin.supportContact.placeholder')"
      />
    </form>
    <template v-if="state === 'ready' && writable" #footer>
      <EditorFooter
        form="support-contact-form"
        :dirty="dirty"
        :saving="save.isPending.value"
        @discard="discard"
      />
    </template>
  </PanelCard>
</template>

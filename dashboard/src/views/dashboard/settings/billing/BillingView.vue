<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channel's plan and what goes with it: the plans on offer, the use of each limit, an invite code and
// the invoices. Each panel reads its own data and refreshes on the
// `billing` config change of the hub.
import SettingsPageFrame from '../components/SettingsPageFrame.vue';
import LimitsPanel from '../resource-limits/components/LimitsPanel.vue';

import InvitePanel from './components/InvitePanel.vue';
import InvoicesPanel from './components/InvoicesPanel.vue';
import PlanPanel from './components/PlanPanel.vue';
import TiersPanel from './components/TiersPanel.vue';
</script>

<template>
  <SettingsPageFrame wide :crumb="$t('dashboard.settings.billing.crumb')">
    <div data-view="billing" class="grid gap-4">
      <PlanPanel />
      <LimitsPanel tier="quiet" />
      <TiersPanel />
      <InvitePanel />
      <InvoicesPanel />
    </div>
  </SettingsPageFrame>
</template>

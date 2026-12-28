<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The controls a person moves around with. The command list is drawn without its search box, which would
// take the focus of the page each time the tab opens.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { Button } from '@/components/ui/button';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { Command, CommandGroup, CommandItem, CommandList } from '@/components/ui/command';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { SidebarMenu, SidebarMenuButton, SidebarMenuItem, SidebarProvider } from '@/components/ui/sidebar';
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs';
import ChevronDown from '~icons/nnz/chevron-down';

import { lookOf, type ControlState } from './families';

const props = defineProps<{ family: string; state: ControlState }>();

const { t } = useI18n();
const look = computed(() => lookOf(props.state));
</script>

<template>
  <Collapsible v-if="family === 'collapsible'" :disabled="look.disabled">
    <CollapsibleTrigger as-child>
      <Button variant="outline" :data-focus-shown="look['data-focus-shown']">
        {{ t('dashboard.catalog.controls.demo.open') }}
        <ChevronDown aria-hidden="true" />
      </Button>
    </CollapsibleTrigger>
    <CollapsibleContent class="pt-2 text-sm">
      {{ t('dashboard.catalog.controls.demo.text') }}
    </CollapsibleContent>
  </Collapsible>
  <Command v-else-if="family === 'command'" class="border">
    <CommandList>
      <CommandGroup>
        <CommandItem value="first">{{ t('dashboard.catalog.controls.demo.first') }}</CommandItem>
        <CommandItem value="second" :disabled="look.disabled">
          {{ t('dashboard.catalog.controls.demo.second') }}
        </CommandItem>
      </CommandGroup>
    </CommandList>
  </Command>
  <DropdownMenu v-else-if="family === 'dropdown-menu'">
    <DropdownMenuTrigger as-child>
      <Button variant="outline">
        {{ t('dashboard.catalog.controls.demo.open') }}
        <ChevronDown aria-hidden="true" />
      </Button>
    </DropdownMenuTrigger>
    <DropdownMenuContent>
      <DropdownMenuItem>{{ t('dashboard.catalog.controls.demo.first') }}</DropdownMenuItem>
      <DropdownMenuItem disabled>{{ t('dashboard.catalog.controls.demo.second') }}</DropdownMenuItem>
    </DropdownMenuContent>
  </DropdownMenu>
  <SidebarProvider v-else-if="family === 'sidebar'" :open="true" class="min-h-0">
    <SidebarMenu>
      <SidebarMenuItem>
        <SidebarMenuButton v-bind="look">
          {{ t('dashboard.catalog.controls.demo.label') }}
        </SidebarMenuButton>
      </SidebarMenuItem>
    </SidebarMenu>
  </SidebarProvider>
  <Tabs v-else-if="family === 'tabs'" default-value="first">
    <TabsList>
      <TabsTrigger value="first">{{ t('dashboard.catalog.controls.demo.first') }}</TabsTrigger>
      <TabsTrigger value="second" v-bind="look">
        {{ t('dashboard.catalog.controls.demo.second') }}
      </TabsTrigger>
    </TabsList>
  </Tabs>
</template>

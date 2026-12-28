<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What opens above the page, each from the button that opens it.
import { useI18n } from 'vue-i18n';

import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  AlertDialogTrigger,
} from '@/components/ui/alert-dialog';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog';
import {
  Drawer,
  DrawerContent,
  DrawerDescription,
  DrawerHeader,
  DrawerTitle,
  DrawerTrigger,
} from '@/components/ui/drawer';
import { OffReason } from '@/components/ui/off-reason';
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover';
import {
  ResponsivePopover,
  ResponsivePopoverContent,
  ResponsivePopoverTrigger,
} from '@/components/ui/responsive-popover';
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetDescription,
  SheetFooter,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from '@/components/ui/sheet';
import { Switch } from '@/components/ui/switch';
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip';
import ChevronDown from '~icons/nnz/chevron-down';

import type { ControlState } from './families';

defineProps<{ family: string; state: ControlState }>();

const { t } = useI18n();
</script>

<template>
  <AlertDialog v-if="family === 'alert-dialog'">
    <AlertDialogTrigger as-child>
      <Button variant="outline">{{ t('dashboard.catalog.controls.demo.open') }}</Button>
    </AlertDialogTrigger>
    <AlertDialogContent>
      <AlertDialogHeader>
        <AlertDialogTitle>{{ t('dashboard.catalog.controls.demo.title') }}</AlertDialogTitle>
        <AlertDialogDescription>{{ t('dashboard.catalog.controls.demo.text') }}</AlertDialogDescription>
      </AlertDialogHeader>
      <AlertDialogFooter>
        <AlertDialogCancel>{{ t('common.close') }}</AlertDialogCancel>
        <AlertDialogAction>{{ t('dashboard.catalog.controls.demo.action') }}</AlertDialogAction>
      </AlertDialogFooter>
    </AlertDialogContent>
  </AlertDialog>
  <Dialog v-else-if="family === 'dialog'">
    <DialogTrigger as-child>
      <Button variant="outline">{{ t('dashboard.catalog.controls.demo.open') }}</Button>
    </DialogTrigger>
    <DialogContent :show-close-button="false">
      <DialogHeader>
        <DialogTitle>{{ t('dashboard.catalog.controls.demo.title') }}</DialogTitle>
        <DialogDescription>{{ t('dashboard.catalog.controls.demo.text') }}</DialogDescription>
      </DialogHeader>
      <DialogFooter>
        <DialogClose as-child>
          <Button variant="outline">{{ t('common.close') }}</Button>
        </DialogClose>
      </DialogFooter>
    </DialogContent>
  </Dialog>
  <Drawer v-else-if="family === 'drawer'">
    <DrawerTrigger as-child>
      <Button variant="outline">{{ t('dashboard.catalog.controls.demo.open') }}</Button>
    </DrawerTrigger>
    <DrawerContent>
      <DrawerHeader>
        <DrawerTitle>{{ t('dashboard.catalog.controls.demo.title') }}</DrawerTitle>
        <DrawerDescription>{{ t('dashboard.catalog.controls.demo.text') }}</DrawerDescription>
      </DrawerHeader>
    </DrawerContent>
  </Drawer>
  <OffReason v-else-if="family === 'off-reason'" :reason="t('dashboard.catalog.controls.demo.offReason')">
    <Switch disabled :aria-label="t('dashboard.catalog.controls.demo.choice')" />
  </OffReason>
  <Popover v-else-if="family === 'popover'">
    <PopoverTrigger as-child>
      <Button variant="outline">
        {{ t('dashboard.catalog.controls.demo.open') }}
        <ChevronDown aria-hidden="true" />
      </Button>
    </PopoverTrigger>
    <PopoverContent>{{ t('dashboard.catalog.controls.demo.text') }}</PopoverContent>
  </Popover>
  <ResponsivePopover v-else-if="family === 'responsive-popover'">
    <ResponsivePopoverTrigger as-child>
      <Button variant="outline">
        {{ t('dashboard.catalog.controls.demo.open') }}
        <ChevronDown aria-hidden="true" />
      </Button>
    </ResponsivePopoverTrigger>
    <ResponsivePopoverContent :title="t('dashboard.catalog.controls.demo.title')">
      <p class="p-3 text-sm">{{ t('dashboard.catalog.controls.demo.text') }}</p>
    </ResponsivePopoverContent>
  </ResponsivePopover>
  <Sheet v-else-if="family === 'sheet'">
    <SheetTrigger as-child>
      <Button variant="outline">{{ t('dashboard.catalog.controls.demo.open') }}</Button>
    </SheetTrigger>
    <SheetContent :show-close-button="false">
      <SheetHeader>
        <SheetTitle>{{ t('dashboard.catalog.controls.demo.title') }}</SheetTitle>
        <SheetDescription>{{ t('dashboard.catalog.controls.demo.text') }}</SheetDescription>
      </SheetHeader>
      <SheetFooter>
        <SheetClose as-child>
          <Button variant="outline">{{ t('common.close') }}</Button>
        </SheetClose>
      </SheetFooter>
    </SheetContent>
  </Sheet>
  <Tooltip v-else-if="family === 'tooltip'">
    <TooltipTrigger as-child>
      <Button variant="outline">{{ t('dashboard.catalog.controls.demo.hover') }}</Button>
    </TooltipTrigger>
    <TooltipContent>{{ t('dashboard.catalog.controls.demo.text') }}</TooltipContent>
  </Tooltip>
</template>

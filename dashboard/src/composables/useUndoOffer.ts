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

import { toValue, type MaybeRefOrGetter } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { errorToast, toastWithUndo } from '@/composables/useActionToast';

export type UndoOffer = {
  // What the Undo is about (one person's timeout). A newer offer for the same thing replaces the older one.
  about: string;
  message: string;
  undo: () => void;
};

// The Undo toasts on screen. They outlive the view that made them, so every view shares this list.
const offers = new Map<string, string | number>();

// An Undo for an action on a person. An old Undo never undoes a later action: the owner withdraws it when
// something newer happens to the same person, and it does nothing once another channel is open.
export function useUndoOffer(channelId: MaybeRefOrGetter<string | null>) {
  const { t } = useI18n();

  function withdraw(about: string): void {
    const shown = offers.get(about);

    if (shown !== undefined) {
      toast.dismiss(shown);
    }

    offers.delete(about);
  }

  function offer({ about, message, undo }: UndoOffer): void {
    const madeIn = toValue(channelId);

    withdraw(about);

    offers.set(about, toastWithUndo(message, () => {
      offers.delete(about);

      if (toValue(channelId) !== madeIn) {
        errorToast({ what: t('common.flow.undoOtherChannel') });

        return;
      }

      undo();
    }));
  }

  return { offer, withdraw };
}

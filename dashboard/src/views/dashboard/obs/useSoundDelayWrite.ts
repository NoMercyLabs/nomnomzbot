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

import type { MaybeRefOrGetter } from 'vue';
import { useI18n } from 'vue-i18n';

import { useObsSetInputSyncOffset } from '@/api/obs';
import { useUndoOffer } from '@/composables/useUndoOffer';

import { toastObsError } from './obsToast';

export type SoundDelayChange = {
  inputName: string;
  before: number;
  next: number;
};

function undoAbout(inputName: string): string {
  return `obs-sound-delay:${inputName}`;
}

// Sends a new sound delay of an input to OBS and offers to undo it. A refusal shows as a toast.
export function useSoundDelayWrite(channelId: MaybeRefOrGetter<string | null>) {
  const { t } = useI18n();
  const setOffset = useObsSetInputSyncOffset(channelId);
  const { offer, withdraw } = useUndoOffer(channelId);

  function withdrawUndo(inputName: string): void {
    withdraw(undoAbout(inputName));
  }

  function putBack(inputName: string, before: number): void {
    // The Undo can outlive the view that made it, and only the promise still reports a refusal then.
    setOffset.mutateAsync({ inputName, syncOffsetMs: before }).catch(toastObsError);
  }

  // True when OBS took the delay.
  async function write({ inputName, before, next }: SoundDelayChange): Promise<boolean> {
    const isTaken = await setOffset.mutateAsync({ inputName, syncOffsetMs: next }).then(
      () => true,
      (error: Error) => {
        toastObsError(error);

        return false;
      },
    );

    if (isTaken) {
      offer({
        about: undoAbout(inputName),
        message: t('dashboard.obs.audio.delay.changed', { name: inputName, value: next }),
        undo: () => putBack(inputName, before),
      });
    }

    return isTaken;
  }

  return { write, withdrawUndo };
}

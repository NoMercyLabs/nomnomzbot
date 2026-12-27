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

import {
  useBanQueueItem,
  useMoveQueueItem,
  usePromoteQueueItem,
  useRemoveQueueItem,
  useRestoreQueueItem,
  type MusicQueue,
  type QueuedSong,
  type QueueItem,
} from '@/api/music';
import { toastSuccess, toastWithUndo } from '@/composables/useActionToast';

type SongChange = {
  song: QueuedSong;
  sent: Promise<MusicQueue>;
  done: 'removed' | 'banned' | 'promoted' | 'moved';
  undo: (song: QueuedSong) => void;
};

function songOf(item: QueueItem) {
  return {
    code: item.code,
    position: Number(item.position),
    title: item.trackName,
  } as const satisfies QueuedSong;
}

/** What a moderator does to one song in the queue. Each change says when it is done and offers an Undo. */
export function useQueueChanges(channelId: MaybeRefOrGetter<string | null>) {
  const { t } = useI18n();
  const promoting = usePromoteQueueItem(channelId);
  const moving = useMoveQueueItem(channelId);
  const removing = useRemoveQueueItem(channelId);
  const banning = useBanQueueItem(channelId);
  const restoring = useRestoreQueueItem(channelId);

  async function report({ song, sent, done, undo }: SongChange): Promise<void> {
    try {
      await sent;
    } catch {
      // The save itself put the refusal in the error inbox.
      return;
    }

    const message = t(`dashboard.music.queue.${done}`, { title: song.title });

    // Without a code the bot cannot find the song again, so there is no Undo to offer.
    if (song.code === '') {
      toastSuccess(message);

      return;
    }

    toastWithUndo(message, () =>
      undo(song));
  }

  function moveBack(song: QueuedSong): void {
    moving.mutate({ ...song, toPosition: song.position });
  }

  function putBack({ code, title }: QueuedSong): void {
    restoring.mutate({ code, title });
  }

  function promote(item: QueueItem): void {
    const song = songOf(item);

    void report({
      song,
      sent: promoting.mutateAsync(song),
      done: 'promoted',
      undo: moveBack,
    });
  }

  function move(item: QueueItem, target: QueueItem): void {
    const song = songOf(item);

    void report({
      song,
      sent: moving.mutateAsync({ ...song, toPosition: Number(target.position) }),
      done: 'moved',
      undo: moveBack,
    });
  }

  function remove(item: QueueItem): void {
    const song = songOf(item);

    void report({
      song,
      sent: removing.mutateAsync(song),
      done: 'removed',
      undo: putBack,
    });
  }

  function ban(item: QueueItem): void {
    const song = songOf(item);

    void report({
      song,
      sent: banning.mutateAsync(song),
      done: 'banned',
      undo: putBack,
    });
  }

  return {
    promote,
    move,
    remove,
    ban,
  };
}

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

// The one clip player of the overlay widgets (media_share and shoutout_clip). A widget is one file and cannot
// import from a sibling, so this code ships in the player script the bot serves (entry.ts) and each widget
// reaches it through window.NomNomzPlayer.createClipController.

export interface ClipItem {
  id: string;
  title: string;
  url: string;
}

/** The NoMercy video player. The bot serves it, and it picks the best quality the clip has. */
export interface ClipPlayer {
  addPlugin(plugin: object, options: object): ClipPlayer;
  setup(config: { playlist: ClipItem[] }): ClipPlayer;
  on(event: string, handler: () => void): void;
  queue(items: ClipItem[]): void;
  playItem(index: number): void;
  play(): Promise<void>;
  pause(): Promise<void>;
  stop(): Promise<void>;
  time(): number;
  time(seconds: number): Promise<void>;
  duration(): number;
  volume(): number;
  volume(level: number): Promise<void>;
}

export interface ClipPlayerLibrary {
  nmplayer(containerId: string): ClipPlayer;
  TwitchPlugin: object;
}

/** What the widget does on the player's events. Events of a clip that was replaced or stopped never arrive. */
export interface ClipHandlers {
  onPlaying(): void;
  onPause?(): void;
  onEnded(): void;
  /** The player failed, the clip did not load, or it did not start in time. */
  onError(): void;
}

export interface ClipRequest {
  /** The clip slug. */
  slug: string;
  /** The id the player gets. Each load makes it unique, so a clip that played before starts from the top. */
  id: string;
  title: string;
  volume: number;
}

export interface ClipController {
  /** The player, once the first clip made it. */
  player(): ClipPlayer | undefined;
  /** Stops the old clip, loads this one and plays it. A newer call or a stop makes an older one give up. */
  play(request: ClipRequest): Promise<void>;
  /** Stops the clip and ignores its events from now on. */
  stop(): void;
}

export const CLIP_URL_BASE = 'https://clips.twitch.tv/';
export const CLIP_START_TIMEOUT_MS = 20_000;

/** A stopped player may refuse. The next clip fixes it. */
function quiet(action: Promise<void> | undefined): void {
  action?.catch(() => {});
}

export function createClipController(
  library: ClipPlayerLibrary,
  containerId: string,
  handlers: ClipHandlers,
) {
  let clipPlayer: ClipPlayer | undefined;
  /** Goes up with each play and each stop, so a slow older load knows it is too late. */
  let loadCount = 0;
  /** False while one clip makes way for the next, so the old clip's events are ignored. */
  let armed = false;
  let started = false;
  let everLoaded = false;
  let firstPlayPending = false;

  function whenArmed(handler: (() => void) | undefined): () => void {
    return () => {
      if (armed) {
        handler?.();
      }
    };
  }

  /** A new player only loads its first clip, so that one is played once it can. */
  function playFirstClip(): void {
    if (!firstPlayPending) return;

    firstPlayPending = false;
    quiet(clipPlayer?.play());
  }

  function onPlaying(): void {
    started = true;
    handlers.onPlaying();
  }

  function ensurePlayer(): ClipPlayer {
    if (clipPlayer)
      return clipPlayer;

    const created = library.nmplayer(containerId)
      .addPlugin(library.TwitchPlugin, {})
      .setup({ playlist: [] });

    created.on('canplay', playFirstClip);
    created.on('playing', whenArmed(onPlaying));
    created.on('pause', whenArmed(handlers.onPause));
    created.on('ended', whenArmed(handlers.onEnded));
    created.on('error', whenArmed(handlers.onError));
    clipPlayer = created;

    return created;
  }

  async function start(request: ClipRequest, loadNumber: number): Promise<void> {
    const player = ensurePlayer();

    await player.stop();

    if (loadNumber !== loadCount) return;

    player.queue([{
      id: request.id,
      title: request.title,
      url: CLIP_URL_BASE + encodeURIComponent(request.slug),
    }]);

    armed = true;
    await player.volume(request.volume);
    firstPlayPending = !everLoaded;
    everLoaded = true;
    player.playItem(0);

    window.setTimeout(() => {
      if (loadNumber === loadCount && !started) {
        handlers.onError();
      }
    }, CLIP_START_TIMEOUT_MS);
  }

  return {
    player: () => clipPlayer,

    async play(request: ClipRequest): Promise<void> {
      loadCount += 1;
      armed = false;
      started = false;

      const loadNumber = loadCount;

      try {
        await start(request, loadNumber);
      } catch (error) {
        console.error('[clip player]', error);

        if (loadNumber === loadCount) {
          handlers.onError();
        }
      }
    },

    stop(): void {
      armed = false;
      loadCount += 1;
      quiet(clipPlayer?.stop());
    },
  } as const satisfies ClipController;
}

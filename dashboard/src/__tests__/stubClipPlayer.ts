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

import { type ClipHandlers, createClipController } from '@/overlay-player/clipController';

// The outside world of the clip widgets (media_share, shoutout_clip): a stub NoMercy player that behaves like the
// real one (events on transport), and the player script that hands the widget the real clip controller.

export interface PlayerItem {
  id: string;
  title: string;
  url: string;
}

export class StubPlayer {
  listeners: Record<string, Array<() => void>> = {};
  queued: PlayerItem[][] = [];
  calls: string[] = [];
  position = 0;
  length = 0;
  level = 100;
  plugins: unknown[] = [];
  endOnStop = false;
  playsAtOnce = true;
  ready = false;
  loads = 0;

  addPlugin(plugin: unknown): this {
    this.plugins.push(plugin);

    return this;
  }

  setup(): this {
    return this;
  }

  on(event: string, cb: () => void): void {
    this.listeners[event] = [...(this.listeners[event] ?? []), cb];
  }

  emit(event: string): void {
    for (const cb of this.listeners[event] ?? []) {
      cb();
    }
  }

  queue(items: PlayerItem[]): void {
    this.queued.push(items);
    this.position = 0;
  }

  item(): PlayerItem | undefined {
    return this.queued.at(-1)?.[0];
  }

  // The real player: queue() alone never swaps the video, and on the first item playItem() is a no-op that
  // only loads it, so nothing plays until play() runs after canplay. A play() before that is interrupted.
  playItem(_index: number): void {
    this.calls.push('playItem');
    this.loads += 1;

    if (this.loads === 1) {
      this.ready = true;
      this.emit('canplay');

      return;
    }

    if (this.playsAtOnce) {
      this.emit('playing');
    }
  }

  play(): Promise<void> {
    if (!this.ready) {
      return Promise.reject(new Error('The play() request was interrupted by a call to pause().'));
    }

    this.calls.push('play');

    if (this.playsAtOnce) {
      this.emit('playing');
    }

    return Promise.resolve();
  }

  pause(): Promise<void> {
    this.calls.push('pause');
    this.emit('pause');

    return Promise.resolve();
  }

  stop(): Promise<void> {
    this.calls.push('stop');

    if (this.endOnStop) {
      this.emit('ended');
    }

    return Promise.resolve();
  }

  time(): number;
  time(seconds: number): Promise<void>;
  time(seconds?: number): number | Promise<void> {
    if (seconds === undefined)
      return this.position;

    this.calls.push(`time:${seconds}`);
    this.position = seconds;

    return Promise.resolve();
  }

  duration(): number {
    return this.length;
  }

  volume(): number;
  volume(level: number): Promise<void>;
  volume(level?: number): number | Promise<void> {
    if (level === undefined)
      return this.level;

    this.calls.push(`volume:${level}`);
    this.level = level;

    return Promise.resolve();
  }
}

/** What the SDK's loadClipPlayer gives: the real clip controller, on the stub player. */
export function stubPlayerScript(current: () => StubPlayer) {
  return {
    createClipController: (containerId: string, handlers: ClipHandlers) =>
      createClipController(
        { nmplayer: current, TwitchPlugin: class TwitchPluginStub {} },
        containerId,
        handlers,
      ),
  } as const satisfies NnzClipPlayerModule;
}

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

import type { NowPlayingPayload } from "@nomnomzbot/streamdeck-shared";

/** Position-anchor extrapolation (widget-sdk.md §9, reused client-side per streamdeck-plugin.md P4). */
export class NowPlayingState {
  private anchor: NowPlayingPayload | null = null;
  private receivedAtMs = 0;
  private listeners = new Set<() => void>();

  apply(payload: NowPlayingPayload): void {
    this.anchor = payload;
    this.receivedAtMs = Date.now();
    for (const listener of this.listeners) listener();
  }

  /** Returns the function that removes the listener again. */
  onChange(listener: () => void): () => void {
    this.listeners.add(listener);
    return () => void this.listeners.delete(listener);
  }

  get current(): NowPlayingPayload | null {
    return this.anchor;
  }

  /** Extrapolated elapsed position right now — frozen while paused, drifting forward while playing.
   * Clamped to the track's duration: without this, a key can visibly count past the end of the song
   * while waiting for the next `song.changed` push to land, which reads as broken rather than "about
   * to switch tracks". */
  elapsedMs(): number {
    if (!this.anchor) return 0;
    const raw = this.anchor.isPlaying
      ? this.anchor.positionMs + (Date.now() - this.receivedAtMs)
      : this.anchor.positionMs;
    return this.anchor.durationMs > 0 ? Math.min(raw, this.anchor.durationMs) : raw;
  }

  formattedElapsed(): string {
    const totalSeconds = Math.max(0, Math.floor(this.elapsedMs() / 1000));
    const minutes = Math.floor(totalSeconds / 60);
    const seconds = totalSeconds % 60;
    return `${minutes}:${seconds.toString().padStart(2, "0")}`;
  }
}

export const nowPlayingState = new NowPlayingState();

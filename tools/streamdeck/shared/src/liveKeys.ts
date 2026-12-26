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

import streamDeck, { type WillAppearEvent } from "@elgato/streamdeck";
import type { JsonObject } from "@elgato/utils";

/** What one key shows. A part that is left out is left as it is on the key. */
export interface KeyFace {
  image: string;
  title?: string;
  /** The manifest state behind the image. Only a key with two states has one. */
  state?: 0 | 1;
}

type AppearedAction<TSettings extends JsonObject> = WillAppearEvent<TSettings>["action"];

interface VisibleKey<TSettings extends JsonObject> {
  action: AppearedAction<TSettings>;
  settings: TSettings;
  shown: Partial<KeyFace>;
  stop: () => void;
}

interface KeySource<TSettings extends JsonObject> {
  face: (settings: TSettings) => KeyFace | Promise<KeyFace>;
  /** Starts whatever makes a visible key change; returns the function that stops it again. */
  watch?: (redraw: () => void) => () => void;
}

/**
 * Keeps the visible keys of one action up to date. A key is watched only while it is visible, only a changed part
 * is sent, and new faces wait until the Stream Deck app has answered: an app that stops reading never makes this
 * process queue images in memory.
 */
export class LiveKeys<TSettings extends JsonObject> {
  private readonly visible = new Map<string, VisibleKey<TSettings>>();
  private readonly changed = new Set<string>();
  private sending = false;

  constructor(private readonly source: KeySource<TSettings>) {}

  async appear(action: AppearedAction<TSettings>, settings: TSettings): Promise<void> {
    this.disappear(action.id);
    const stop = this.source.watch?.(() => void this.redraw(action.id)) ?? (() => undefined);
    this.visible.set(action.id, { action, settings, shown: {}, stop });
    await this.redraw(action.id);
  }

  async changeSettings(id: string, settings: TSettings): Promise<void> {
    const key = this.visible.get(id);
    if (!key) return;
    key.settings = settings;
    await this.redraw(id);
  }

  disappear(id: string): void {
    this.visible.get(id)?.stop();
    this.visible.delete(id);
    this.changed.delete(id);
  }

  private async redraw(id: string): Promise<void> {
    this.changed.add(id);
    if (this.sending) return;
    this.sending = true;
    try {
      while (this.changed.size > 0) {
        const ids = [...this.changed];
        this.changed.clear();
        const sent = await Promise.all(ids.map((next) => this.show(next)));
        if (sent.includes(true)) await appHasCaughtUp();
      }
    } finally {
      this.sending = false;
    }
  }

  /** Sends what differs from the key's last face. True when something was sent. */
  private async show(id: string): Promise<boolean> {
    const key = this.visible.get(id);
    if (!key) return false;
    try {
      const face = await this.source.face(key.settings);
      if (this.visible.get(id) !== key) return false;

      const { action, shown } = key;
      const sends: Promise<void>[] = [];
      // The state goes first: the image covers the picture that belongs to it.
      if (face.state !== undefined && face.state !== shown.state && action.isKey()) {
        sends.push(action.setState(face.state));
      }
      if (face.image !== shown.image) sends.push(action.setImage(face.image));
      if (face.title !== undefined && face.title !== shown.title) sends.push(action.setTitle(face.title));
      key.shown = face;
      await Promise.all(sends);
      return sends.length > 0;
    } catch (error) {
      key.shown = {};
      streamDeck.logger.warn(`A key could not be drawn: ${error instanceof Error ? error.message : "unknown error"}`);
      return false;
    }
  }
}

/** The app answers in order, so its answer to this read means that it has taken every image before it. */
async function appHasCaughtUp(): Promise<void> {
  await streamDeck.settings.getGlobalSettings();
}

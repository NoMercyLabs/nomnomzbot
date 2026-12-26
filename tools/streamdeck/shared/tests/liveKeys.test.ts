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

import { beforeEach, describe, expect, it, vi } from "vitest";
import streamDeck, { type WillAppearEvent } from "@elgato/streamdeck";
import type { JsonObject } from "@elgato/utils";
import { LiveKeys } from "../src/liveKeys.js";

type AppearedAction = WillAppearEvent<JsonObject>["action"];

let answers: (() => void)[] = [];
let listeners: Set<() => void>;
let song: string;

/** One key of the fake Stream Deck, with everything that was drawn on it. */
function fakeKey(id: string): { action: AppearedAction; drawn: string[] } {
  const drawn: string[] = [];
  const draw = (part: string) => {
    drawn.push(part);
    return Promise.resolve();
  };
  const action = {
    id,
    isKey: () => true,
    setImage: (image: string) => draw(image),
    setTitle: (title: string) => draw(`title ${title}`),
    setState: (state: number) => draw(`state ${state}`),
  } as unknown as AppearedAction;
  return { action, drawn };
}

function songKeys(): LiveKeys<JsonObject> {
  return new LiveKeys<JsonObject>({
    face: (settings) => ({ image: `${song} on ${String(settings.color ?? "black")}` }),
    watch: (redraw) => {
      listeners.add(redraw);
      return () => void listeners.delete(redraw);
    },
  });
}

function play(next: string): void {
  song = next;
  for (const listener of listeners) listener();
}

const settle = () => new Promise<void>((resolve) => setTimeout(resolve, 0));

async function appAnswers(): Promise<void> {
  for (const answer of answers.splice(0)) answer();
  await settle();
}

beforeEach(() => {
  answers = [];
  listeners = new Set();
  song = "first";
  vi.spyOn(streamDeck.settings, "getGlobalSettings").mockImplementation(
    () => new Promise((resolve) => answers.push(() => resolve({}))),
  );
});

describe("LiveKeys", () => {
  it("stops watching a key that leaves, so 100 page switches leave one listener for the visible key", async () => {
    const keys = songKeys();
    const { action, drawn } = fakeKey("a");

    for (let i = 0; i < 100; i++) {
      void keys.appear(action, {});
      keys.disappear("a");
    }
    void keys.appear(action, {});
    await settle();
    await appAnswers();
    drawn.length = 0;
    play("second");
    await settle();

    expect(listeners.size).toBe(1);
    expect(drawn).toEqual(["second on black"]);
  });

  it("holds one newest image while the app does not read, however often the key changes", async () => {
    const { action, drawn } = fakeKey("a");
    void songKeys().appear(action, {});
    await settle();

    for (let i = 0; i < 500; i++) play(`song ${i}`);
    await settle();
    expect(drawn).toEqual(["first on black"]);

    await appAnswers();
    expect(drawn).toEqual(["first on black", "song 499 on black"]);
  });

  it("sends nothing when the face did not change", async () => {
    const { action, drawn } = fakeKey("a");
    void songKeys().appear(action, {});
    await settle();
    await appAnswers();

    play("first");
    await settle();

    expect(drawn).toEqual(["first on black"]);
  });

  it("draws the full face again when a key comes back", async () => {
    const keys = songKeys();
    const { action, drawn } = fakeKey("a");
    void keys.appear(action, {});
    await settle();
    await appAnswers();

    keys.disappear("a");
    void keys.appear(action, {});
    await settle();

    expect(drawn).toEqual(["first on black", "first on black"]);
  });

  it("keeps new settings for later changes and updates two keys of one action", async () => {
    const keys = songKeys();
    const first = fakeKey("a");
    const second = fakeKey("b");
    void keys.appear(first.action, {});
    void keys.appear(second.action, {});
    await settle();
    await appAnswers();
    await appAnswers();

    void keys.changeSettings("a", { color: "red" });
    await settle();
    await appAnswers();
    play("second");
    await settle();
    await appAnswers();

    expect(first.drawn.at(-1)).toBe("second on red");
    expect(second.drawn.at(-1)).toBe("second on black");
  });

  it("sends the state before the image and only the parts that changed", async () => {
    const { action, drawn } = fakeKey("a");
    const keys = new LiveKeys<JsonObject>({
      face: (settings) => ({ state: 1, image: String(settings.image), title: "50%" }),
    });
    void keys.appear(action, { image: "one" });
    await settle();
    await appAnswers();
    void keys.changeSettings("a", { image: "two" });
    await settle();

    expect(drawn).toEqual(["state 1", "one", "title 50%", "two"]);
  });
});

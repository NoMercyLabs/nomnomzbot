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

// The real settings page in a test browser, talking to the real plugin and the fake bot.
import { readFileSync } from "node:fs";
import { describe, it, expect, vi, beforeAll, afterAll, beforeEach } from "vitest";
import { Window } from "happy-dom";
import { RunStepAction, type RunStepSettings } from "../src/actions/runStep.js";
import {
  bot,
  ok,
  resetBot,
  rewardStep,
  rewards,
  settingsFor,
  startBot,
  stopBot,
} from "./fakes.js";
import { sentToSettings } from "./streamDeckFake.js";

vi.mock("@elgato/streamdeck", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@elgato/streamdeck")>()),
  default: (await import("./streamDeckFake.js")).streamDeckFake,
}));

beforeAll(startBot);
afterAll(stopBot);
beforeEach(async () => {
  await resetBot();
  bot.steps = ok([rewardStep]);
});

const fileOf = (path: string) => readFileSync(new URL(path, import.meta.url), "utf8");
const UI = "../bot.nomnomzbot.streamdeck.steps.sdPlugin/ui";
const PAGE = fileOf(`${UI}/run-step.html`);
const SCRIPTS = [
  fileOf("../../shared/ui/shared.js"),
  fileOf(`${UI}/pick-field.js`),
  fileOf(`${UI}/run-step.js`),
].join("\n");

/** Opens the settings of a key and returns what the streamer can see and do. */
function openPage(settings: RunStepSettings) {
  const window = new Window();
  const { document } = window;
  document.body.innerHTML = PAGE.slice(PAGE.indexOf("<body>") + 6, PAGE.indexOf("</body>"));
  const plugin = new RunStepAction();
  let saved: RunStepSettings = settings;
  let socket: FakeSocket | undefined;

  class FakeSocket {
    onopen = () => undefined as void;
    onmessage = (message: { data: string }) => void message;
    constructor() {
      socket = this;
    }
    send(text: string): void {
      const { event, payload } = JSON.parse(text);
      if (event === "setSettings") saved = payload;
      if (event === "sendToPlugin") void relay(payload);
    }
  }

  async function relay(payload: object): Promise<void> {
    const before = sentToSettings.length;
    await plugin.onSendToPlugin({ action: { id: "key-1" }, payload } as never);
    for (const message of sentToSettings.slice(before)) {
      const data = JSON.stringify({ event: "sendToPropertyInspector", payload: message });
      socket?.onmessage({ data });
    }
  }

  const parameters = ["window", "document", "WebSocket", "CustomEvent", "Option"];
  const run = new Function(...parameters, SCRIPTS);
  run(window, document, FakeSocket, window.CustomEvent, window.Option);
  const actionInfo = JSON.stringify({ payload: { settings } });
  const connect = (window as never as { connectElgatoStreamDeckSocket: Function })
    .connectElgatoStreamDeckSocket;
  connect(1, "page-1", "registerPropertyInspector", "{}", actionInfo);
  socket!.onopen();

  const one = (selector: string) => document.querySelector(selector) as never as HTMLInputElement;
  const buttonNamed = (name: string) =>
    [...document.querySelectorAll("button")].find((button) => button.textContent === name)!;
  return {
    saved: () => saved,
    optionLabels: () =>
      [...document.querySelectorAll("#field-0-list option")].map((option) => option.textContent),
    chosen: () => one("#field-0-current").textContent,
    status: () => one("#field-0-status").textContent,
    input: () => one("#field-0"),
    pick(value: string) {
      const list = one("#field-0-list");
      list.value = value;
      list.dispatchEvent(new window.Event("change") as never);
    },
    type(text: string) {
      const input = one("#field-0");
      input.value = text;
      input.dispatchEvent(new window.Event("input") as never);
    },
    press: (name: string) => buttonNamed(name).click(),
  };
}

describe("the settings page", () => {
  it("loads more rewards, searches, and saves the picked name beside the id", async () => {
    const page = openPage(settingsFor(rewardStep, {}));
    await vi.waitFor(() => expect(page.optionLabels()).toHaveLength(25));
    expect(page.status()).toBe("Showing 25 of 30");

    page.press("More");
    await vi.waitFor(() => expect(page.optionLabels()).toHaveLength(30));

    page.type("Reward 07");
    await vi.waitFor(() => expect(page.optionLabels()).toEqual(["Reward 07 (100 points)"]));

    page.pick(rewards[7]!.value);
    expect(page.saved().values).toEqual({ reward_id: rewards[7]!.value });
    expect(page.saved().names).toEqual({ reward_id: "Reward 07" });
    expect(page.chosen()).toBe("Chosen: Reward 07");
  });

  it("gives a saved id its name, also beyond the first page", async () => {
    const page = openPage(settingsFor(rewardStep, { reward_id: rewards[29]!.value }));

    await vi.waitFor(() => expect(page.saved().names).toEqual({ reward_id: "Reward 29" }));
    expect(page.chosen()).toBe("Chosen: Reward 29");
  });

  it("keeps what was typed as a new name or a template, without an old name", async () => {
    const page = openPage({
      ...settingsFor(rewardStep, { reward_id: rewards[1]!.value }),
      names: { reward_id: "Reward 01" },
    });
    page.press("Type a template");
    page.type("{args.1}");

    expect(page.saved().values).toEqual({ reward_id: "{args.1}" });
    expect(page.saved().names).toEqual({});
  });

  it("turns the pick into a text field on a bot without pick lists", async () => {
    bot.options = null;
    const page = openPage(settingsFor(rewardStep, { reward_id: "hydrate" }));

    await vi.waitFor(() => expect(page.input().type).toBe("text"));
    expect(page.input().value).toBe("hydrate");
    page.type("stretch");
    expect(page.saved().values).toEqual({ reward_id: "stretch" });
  });
});

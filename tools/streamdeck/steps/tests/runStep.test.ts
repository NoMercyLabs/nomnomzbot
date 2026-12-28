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

import { describe, it, expect, vi, beforeAll, afterAll, beforeEach } from "vitest";
import { clearPairingState, type StepPayload } from "@nomnomzbot/streamdeck-shared";
import manifest from "../bot.nomnomzbot.streamdeck.steps.sdPlugin/manifest.json";
import { RunStepAction } from "../src/actions/runStep.js";
import {
  TOKEN,
  bot,
  field,
  keyOnDeck,
  ok,
  resetBot,
  settingsFor,
  startBot,
  stepWith,
  stopBot,
} from "./fakes.js";
import { logged, sentToSettings } from "./streamDeckFake.js";

vi.mock("@elgato/streamdeck", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@elgato/streamdeck")>()),
  default: (await import("./streamDeckFake.js")).streamDeckFake,
}));

const sendMessage: StepPayload = stepWith("send_message", [
  field("message", "text", { required: true }),
]);
const everyKind: StepPayload = {
  ...stepWith("made_up_step", [
    field("title", "text"),
    field("duration_seconds", "number"),
    field("enabled", "boolean"),
    field("mode", "enum", { options: ["followers", "off"] }),
    field("labels_on", "enum", { options: ["Gambling", "SexualThemes"], repeatable: true }),
    field("tags", "text", { repeatable: true }),
    field("named_args", "key_value_map"),
    field("moon_phase", "a_kind_from_the_future"),
  ]),
  category: { key: "pipeline.category.stream", text: null },
};

beforeAll(startBot);
afterAll(stopBot);

beforeEach(async () => {
  await resetBot();
  bot.steps = ok([sendMessage, everyKind]);
});

async function openSettings(plugin: RunStepAction, chosen?: string): Promise<Record<string, unknown>> {
  await plugin.onSendToPlugin({ action: { id: "key-1" }, payload: { type: "listSteps", chosen } } as never);
  return sentToSettings.at(-1)!;
}

describe("a press", () => {
  it("runs the chosen step once with its fields and shows the check mark", async () => {
    const key = keyOnDeck(settingsFor(sendMessage, { message: "Hello chat" }));
    await new RunStepAction().onKeyDown(key.event);

    expect(bot.invokes.map(({ authorization, body }) => ({ authorization, body }))).toEqual([
      {
        authorization: `Bearer ${TOKEN}`,
        body: {
          kind: "action",
          actionType: "send_message",
          params: { message: "Hello chat" },
          waitForOutcome: true,
        },
      },
    ]);
    expect(key.signs).toEqual(["ok"]);
  });

  it("that failed shows the alert sign, and the settings show why until the next", async () => {
    const reason = "The bot is not in that channel.";
    bot.invoke = ok({ accepted: true, outcome: "failed", reason });
    const plugin = new RunStepAction();
    const key = keyOnDeck(settingsFor(sendMessage, { message: "Hi" }));
    await plugin.onKeyDown(key.event);

    expect(key.signs).toEqual(["alert"]);
    expect(sentToSettings).toEqual([{ type: "pressed", problem: reason }]);
    expect(await openSettings(plugin)).toHaveProperty("problem", reason);
    expect(bot.invokes).toHaveLength(1);

    bot.invoke = ok({ accepted: true, outcome: "done" });
    await plugin.onKeyDown(key.event);
    expect(await openSettings(plugin)).toHaveProperty("problem", null);
  });

  it("whose step is still running shows the check mark and sends it once", async () => {
    bot.invoke = ok({ accepted: true, outcome: "running" });
    const key = keyOnDeck(settingsFor(sendMessage, { message: "Hi" }));
    await new RunStepAction().onKeyDown(key.event);

    expect(key.signs).toEqual(["ok"]);
    expect(bot.invokes).toHaveLength(1);
  });

  it("on a bot that names no outcome shows the check mark", async () => {
    bot.invoke = ok({ accepted: true, kind: "action" });
    const key = keyOnDeck(settingsFor(sendMessage, { message: "Hi" }));
    await new RunStepAction().onKeyDown(key.event);

    expect(key.signs).toEqual(["ok"]);
  });

  it("sends each field in the type the step reads and leaves empty fields out", async () => {
    const key = keyOnDeck(
      settingsFor(everyKind, {
        title: " ",
        duration_seconds: "2.5",
        enabled: false,
        mode: "off",
        labels_on: ["Gambling"],
        tags: "english\n\n{user}\n{\"request_type\":\"StartRecord\"}",
        named_args: "color: red\nsite: https://example.com",
      }),
    );
    await new RunStepAction().onKeyDown(key.event);

    expect(bot.invokes[0]?.body).toHaveProperty("params", {
      duration_seconds: 2.5,
      enabled: false,
      mode: "off",
      labels_on: ["Gambling"],
      tags: ["english", "{user}", { request_type: "StartRecord" }],
      named_args: { color: "red", site: "https://example.com" },
    });
  });

  it("is dropped while the same press is still on its way", async () => {
    let answer = (): void => undefined;
    bot.holdInvoke = new Promise((resolve) => (answer = resolve));
    const plugin = new RunStepAction();
    const key = keyOnDeck(settingsFor(sendMessage, { message: "Once" }));

    const first = plugin.onKeyDown(key.event);
    await plugin.onKeyDown(key.event);
    answer();
    await first;
    expect(bot.invokes).toHaveLength(1);

    await plugin.onKeyDown(key.event);
    expect(bot.invokes).toHaveLength(2);
  });

  it("that the bot refuses shows the alert sign, and the settings show the reason", async () => {
    const reason = "This key may not run the step 'send_message'. Add the step to the key on the API devices page.";
    bot.invoke = { status: 403, body: { status: "error", message: reason } };
    const plugin = new RunStepAction();
    const key = keyOnDeck(settingsFor(sendMessage, { message: "my private words" }));
    await plugin.onKeyDown(key.event);

    expect(key.signs).toEqual(["alert"]);
    expect(sentToSettings).toEqual([{ type: "pressed", problem: reason }]);
    expect(await openSettings(plugin)).toHaveProperty("problem", reason);
    expect(logged).toEqual(["The step send_message did not run: status 403"]);
  });

  it("with an empty required field asks for that field and sends nothing", async () => {
    const key = keyOnDeck(settingsFor(sendMessage, {}));
    await new RunStepAction().onKeyDown(key.event);

    expect(bot.invokes).toEqual([]);
    expect(key.signs).toEqual(["alert"]);
    expect(sentToSettings).toEqual([{ type: "pressed", problem: "Fill in first: Message." }]);
  });
});

describe("the settings of a key", () => {
  it("list the steps by category and draw a form from the fields", async () => {
    const { groups, notice } = await openSettings(new RunStepAction(), "send_message");

    expect(notice).toBeNull();
    expect(groups).toMatchObject([
      { name: "Chat", steps: [{ type: "send_message", controls: [{ label: "Message", kind: "text", required: true }] }] },
      {
        name: "Stream",
        steps: [
          {
            name: "Made up step",
            controls: [
              { name: "title", kind: "text" },
              { label: "Duration (seconds)", kind: "number" },
              { label: "Enabled", kind: "switch" },
              { kind: "choice", options: [{ value: "followers", label: "Followers only" }, { value: "off", label: "Off" }] },
              { name: "labels_on", kind: "choices" },
              { name: "tags", kind: "lines" },
              { name: "named_args", kind: "pairs" },
              { label: "Moon phase", kind: "text" },
            ],
          },
        ],
      },
    ]);
  });

  it("say that the step was taken away", async () => {
    const { notice } = await openSettings(new RunStepAction(), "ban");
    expect(notice).toMatch(/^This Stream Deck may no longer run "Ban"\./);
  });

  it("tell where to allow steps when the list is empty", async () => {
    bot.steps = ok([]);
    const { notice } = await openSettings(new RunStepAction());
    expect(notice).toMatch(/open Settings, then API and devices/);
  });

  it("do not call a failed list empty", async () => {
    bot.steps = { status: 404, body: {} };
    expect((await openSettings(new RunStepAction())).notice).toMatch(/^Your bot is too old/);

    await clearPairingState();
    expect((await openSettings(new RunStepAction())).notice).toMatch(/^This plugin is not connected/);
  });
});

it("the manifest names the action this plugin registers", () => {
  expect(manifest.Actions.map((entry) => entry.UUID)).toEqual([new RunStepAction().manifestId]);
});

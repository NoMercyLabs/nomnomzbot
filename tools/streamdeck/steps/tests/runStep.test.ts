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
import http from "node:http";
import type { AddressInfo } from "node:net";
import { clearPairingState, setPairingState, type StepPayload } from "@nomnomzbot/streamdeck-shared";
import manifest from "../bot.nomnomzbot.streamdeck.steps.sdPlugin/manifest.json";
import { RunStepAction, type RunStepSettings } from "../src/actions/runStep.js";
import { groupSteps } from "../src/stepList.js";

const TOKEN = "nnzb_ak_test";
const { logged, sentToSettings } = vi.hoisted(() => ({
  logged: [] as string[],
  sentToSettings: [] as Record<string, unknown>[],
}));

vi.mock("@elgato/streamdeck", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@elgato/streamdeck")>()),
  default: {
    logger: { info: (line: string) => logged.push(line), warn: (line: string) => logged.push(line) },
    settings: { getGlobalSettings: () => Promise.resolve({}), setGlobalSettings: () => Promise.resolve() },
    ui: {
      action: { id: "key-1" },
      sendToPropertyInspector: (message: Record<string, unknown>) => {
        sentToSettings.push(message);
        return Promise.resolve();
      },
    },
  },
}));

const text = (key: string) => ({ key, text: null });
const field = (name: string, kind: string, more: object = {}) => ({
  name,
  kind,
  required: false,
  repeatable: false,
  options: null,
  description: null,
  placeholder: null,
  ...more,
});

const sendMessage: StepPayload = {
  type: "send_message",
  category: text("pipeline.category.chat"),
  description: text("pipeline.send_message.description"),
  fields: [field("message", "text", { required: true })],
};
const everyKind: StepPayload = {
  type: "made_up_step",
  category: text("pipeline.category.stream"),
  description: text("pipeline.made_up_step.description"),
  fields: [
    field("title", "text"),
    field("duration_seconds", "number"),
    field("enabled", "boolean"),
    field("mode", "enum", { options: ["followers", "off"] }),
    field("labels_on", "enum", { options: ["Gambling", "SexualThemes"], repeatable: true }),
    field("tags", "text", { repeatable: true }),
    field("named_args", "key_value_map"),
    field("moon_phase", "a_kind_from_the_future"),
  ],
};

interface Answer {
  status: number;
  body: object;
}

let backend: http.Server;
let steps: Answer;
let invoke: Answer;
let holdInvoke: Promise<void>;
let invokes: { authorization: string | undefined; body: unknown }[];

beforeAll(async () => {
  backend = http.createServer(async (req, res) => {
    let sent = "";
    for await (const chunk of req) sent += String(chunk);
    const isInvoke = req.method === "POST" && req.url === "/automation/v1/invoke";
    const isList = req.method === "GET" && req.url === "/automation/v1/steps";
    if (isInvoke) {
      invokes.push({ authorization: req.headers.authorization, body: JSON.parse(sent) });
      await holdInvoke;
    }
    const { status, body } = isInvoke ? invoke : isList ? steps : { status: 404, body: {} };
    res.writeHead(status, { "Content-Type": "application/json" });
    res.end(JSON.stringify(body));
  });
  await new Promise<void>((resolve) => backend.listen(0, "127.0.0.1", resolve));
});

afterAll(() => {
  backend.close();
});

beforeEach(async () => {
  logged.length = 0;
  sentToSettings.length = 0;
  invokes = [];
  holdInvoke = Promise.resolve();
  steps = { status: 200, body: { status: "ok", data: [sendMessage, everyKind] } };
  invoke = { status: 200, body: { status: "ok", data: { accepted: true, kind: "action" } } };
  await setPairingState({
    backendUrl: `http://127.0.0.1:${(backend.address() as AddressInfo).port}`,
    token: TOKEN,
    tokenExpiresAt: new Date(Date.now() + 86_400_000).toISOString(),
    deviceKind: "streamdeck",
  });
});

/** The settings a key has after the streamer picked this step and filled in these values. */
function settingsFor(step: StepPayload, values: RunStepSettings["values"]): RunStepSettings {
  return { step: groupSteps([step])[0]!.steps[0]!, values };
}

/** A key on the deck that remembers which signs it showed. */
function keyOnDeck(settings: RunStepSettings) {
  const signs: string[] = [];
  const action = {
    id: "key-1",
    showOk: () => Promise.resolve(void signs.push("ok")),
    showAlert: () => Promise.resolve(void signs.push("alert")),
  };
  return { signs, event: { action, payload: { settings } } as never };
}

async function openSettings(plugin: RunStepAction, chosen?: string): Promise<Record<string, unknown>> {
  await plugin.onSendToPlugin({ action: { id: "key-1" }, payload: { type: "listSteps", chosen } } as never);
  return sentToSettings.at(-1)!;
}

describe("a press", () => {
  it("runs the chosen step once with its fields and shows the check mark", async () => {
    const key = keyOnDeck(settingsFor(sendMessage, { message: "Hello chat" }));
    await new RunStepAction().onKeyDown(key.event);

    expect(invokes).toEqual([
      {
        authorization: `Bearer ${TOKEN}`,
        body: { kind: "action", actionType: "send_message", params: { message: "Hello chat" } },
      },
    ]);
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

    expect(invokes[0]?.body).toHaveProperty("params", {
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
    holdInvoke = new Promise((resolve) => (answer = resolve));
    const plugin = new RunStepAction();
    const key = keyOnDeck(settingsFor(sendMessage, { message: "Once" }));

    const first = plugin.onKeyDown(key.event);
    await plugin.onKeyDown(key.event);
    answer();
    await first;
    expect(invokes).toHaveLength(1);

    await plugin.onKeyDown(key.event);
    expect(invokes).toHaveLength(2);
  });

  it("that the bot refuses shows the alert sign, and the settings show the reason", async () => {
    const reason = "This key may not run the step 'send_message'. Add the step to the key on the API devices page.";
    invoke = { status: 403, body: { status: "error", message: reason } };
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

    expect(invokes).toEqual([]);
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
    steps = { status: 200, body: { status: "ok", data: [] } };
    const { notice } = await openSettings(new RunStepAction());
    expect(notice).toMatch(/open Settings, then API and devices/);
  });

  it("do not call a failed list empty", async () => {
    steps = { status: 404, body: {} };
    expect((await openSettings(new RunStepAction())).notice).toMatch(/^Your bot is too old/);

    await clearPairingState();
    expect((await openSettings(new RunStepAction())).notice).toMatch(/^This plugin is not connected/);
  });
});

it("the manifest names the action this plugin registers", () => {
  expect(manifest.Actions.map((entry) => entry.UUID)).toEqual([new RunStepAction().manifestId]);
});

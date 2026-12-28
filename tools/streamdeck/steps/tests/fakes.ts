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

// The bot the steps plugin talks to, its test data and a key on the deck.
import http from "node:http";
import type { AddressInfo } from "node:net";
import { setPairingState, type StepPayload } from "@nomnomzbot/streamdeck-shared";
import type { RunStepSettings } from "../src/actions/runStep.js";
import { groupSteps } from "../src/stepList.js";
import { logged, sentToSettings } from "./streamDeckFake.js";

export const TOKEN = "nnzb_ak_test";

const text = (key: string) => ({ key, text: null });
export const field = (name: string, kind: string, more: object = {}) => ({
  name,
  kind,
  required: false,
  repeatable: false,
  options: null,
  description: null,
  placeholder: null,
  ...more,
});

export function stepWith(type: string, fields: StepPayload["fields"]): StepPayload {
  return {
    type,
    category: text("pipeline.category.chat"),
    description: text(`pipeline.${type}.description`),
    fields,
  };
}

export const rewardStep = stepWith("pause_reward", [
  field("reward_id", "reward", { required: true, optionsFrom: "reward", templated: true }),
]);

export const rewards = Array.from({ length: 30 }, (unused, i) => ({
  value: `01J0REWARD${String(i).padStart(2, "0")}`,
  label: `Reward ${String(i).padStart(2, "0")}`,
  secondaryText: "100 points",
  state: "available",
}));

interface Answer {
  status: number;
  body: object;
}

export const ok = (data: object): Answer => ({ status: 200, body: { status: "ok", data } });

interface Request {
  url: URL;
  authorization: string | undefined;
  body: unknown;
}

/** The bot: its answers are set per test, and each request it got is kept. */
export const bot = {
  steps: ok([]),
  invoke: ok({}),
  /** Null answers 404, as a bot from before pick lists does. */
  options: null as ((url: URL) => Answer) | null,
  holdInvoke: Promise.resolve(),
  requests: [] as Request[],
  get invokes(): Request[] {
    return this.requests.filter((request) => request.url.pathname === "/automation/v1/invoke");
  },
};

/** A page of the rewards, or the one reward asked by its id. */
export function rewardPages(url: URL): Answer {
  const value = url.searchParams.get("value");
  const search = url.searchParams.get("search") ?? "";
  const found = rewards.filter((reward) =>
    value === null ? reward.label.includes(search) : reward.value === value,
  );
  const page = Number(url.searchParams.get("page") ?? 1);
  const size = Number(url.searchParams.get("pageSize") ?? 25);
  const items = found.slice((page - 1) * size, page * size);
  return ok({ sourceAvailable: true, items, totalCount: found.length });
}

function answerTo(url: URL): Answer {
  if (url.pathname === "/automation/v1/invoke") return bot.invoke;
  if (url.pathname === "/automation/v1/steps") return bot.steps;
  const isOptions = url.pathname.startsWith("/automation/v1/steps/options/");
  if (isOptions && bot.options) return bot.options(url);
  return { status: 404, body: {} };
}

const server = http.createServer(async (req, res) => {
  let sent = "";
  for await (const chunk of req) sent += String(chunk);
  const url = new URL(req.url ?? "/", "http://bot.example.com");
  const body: unknown = sent === "" ? undefined : JSON.parse(sent);
  bot.requests.push({ url, authorization: req.headers.authorization, body });
  if (url.pathname === "/automation/v1/invoke") await bot.holdInvoke;
  const answer = answerTo(url);
  res.writeHead(answer.status, { "Content-Type": "application/json" });
  res.end(JSON.stringify(answer.body));
});

export function startBot(): Promise<void> {
  return new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
}

export function stopBot(): void {
  server.close();
}

/** A fresh bot and a paired plugin for one test. */
export async function resetBot(): Promise<void> {
  logged.length = 0;
  sentToSettings.length = 0;
  bot.requests = [];
  bot.holdInvoke = Promise.resolve();
  bot.options = rewardPages;
  bot.invoke = ok({ accepted: true, kind: "action", outcome: "done" });
  await setPairingState({
    backendUrl: `http://127.0.0.1:${(server.address() as AddressInfo).port}`,
    token: TOKEN,
    tokenExpiresAt: new Date(Date.now() + 86_400_000).toISOString(),
    deviceKind: "streamdeck",
  });
}

/** The settings a key has after the streamer picked this step and filled in these values. */
export function settingsFor(
  step: StepPayload,
  values: RunStepSettings["values"],
): RunStepSettings {
  return { step: groupSteps([step])[0]!.steps[0]!, values };
}

/** A key on the deck that remembers which signs, title and settings it got. */
export function keyOnDeck(settings: RunStepSettings) {
  const signs: string[] = [];
  const titles: (string | undefined)[] = [];
  const saved: RunStepSettings[] = [];
  const action = {
    id: "key-1",
    isKey: () => true,
    showOk: () => Promise.resolve(void signs.push("ok")),
    showAlert: () => Promise.resolve(void signs.push("alert")),
    setTitle: (title?: string) => Promise.resolve(void titles.push(title)),
    setSettings: (next: RunStepSettings) => Promise.resolve(void saved.push(next)),
  };
  return { signs, titles, saved, event: { action, payload: { settings } } as never };
}

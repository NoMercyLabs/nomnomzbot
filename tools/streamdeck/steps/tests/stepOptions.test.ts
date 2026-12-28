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
import { clearPairingState } from "@nomnomzbot/streamdeck-shared";
import { RunStepAction } from "../src/actions/runStep.js";
import { formOf } from "../src/stepForm.js";
import type { OptionsRequest } from "../src/stepOptions.js";
import {
  bot,
  field,
  keyOnDeck,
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
beforeEach(resetBot);

const discordFields = formOf([
  field("server_id", "discord_server", { optionsFrom: "discord_server" }),
  field("channel_id", "discord_channel", { optionsFrom: "discord_channel" }),
  field("message", "text"),
]);

/** What the settings page asks the plugin, and what it gets back. */
async function askList(more: Partial<OptionsRequest>) {
  const request: OptionsRequest = {
    type: "listOptions",
    field: "reward_id",
    ticket: 3,
    search: "",
    page: 1,
    controls: settingsFor(rewardStep, {}).step!.controls,
    values: {},
    ...more,
  };
  const event = { action: { id: "key-1" }, payload: request };
  await new RunStepAction().onSendToPlugin(event as never);
  return sentToSettings.at(-1)!;
}

describe("a pick list", () => {
  it("draws a field with a list of choices as a pick, and a plain one as before", () => {
    expect(discordFields).toMatchObject([
      { kind: "pick", optionsFrom: "discord_server" },
      { kind: "pick", optionsFrom: "discord_channel" },
      { kind: "text" },
    ]);
  });

  it("asks one page, and says that more follow", async () => {
    const answer = await askList({});

    expect(answer).toMatchObject({ ticket: 3, total: 30, hasMore: true, notice: null });
    expect(answer.items).toEqual(rewards.slice(0, 25));
    expect(bot.requests[0]?.url.search).toBe("?page=1&pageSize=25");
  });

  it("loads the next page, which is the last", async () => {
    const answer = await askList({ page: 2 });

    expect(answer.items).toEqual(rewards.slice(25));
    expect(answer).toHaveProperty("hasMore", false);
  });

  it("searches on the bot", async () => {
    const answer = await askList({ search: "Reward 07" });

    expect(answer.items).toEqual([rewards[7]]);
    expect(bot.requests[0]?.url.searchParams.get("search")).toBe("Reward 07");
  });

  it("narrows by the other choices of the step", async () => {
    await askList({
      field: "channel_id",
      controls: discordFields,
      values: { server_id: "4411", channel_id: "9", message: "Hi" },
    });

    expect(bot.requests[0]?.url.pathname).toBe("/automation/v1/steps/options/discord_channel");
    expect(bot.requests[0]?.url.searchParams.getAll("context")).toEqual(["server_id=4411"]);
  });

  it("is typed in on a bot without pick lists", async () => {
    bot.options = null;
    expect(await askList({})).toMatchObject({ isOldBot: true, items: [], notice: null });
  });

  it("says why the bot cannot read the source", async () => {
    const unavailableReason = "Connect Discord first.";
    bot.options = () => ok({ sourceAvailable: false, unavailableReason, items: [], totalCount: 0 });

    expect(await askList({})).toMatchObject({ notice: unavailableReason, isOldBot: false });
  });

  it("shows why the bot refused, or that the plugin is not connected", async () => {
    bot.options = () => ({ status: 403, body: { status: "error", message: "Not for this key." } });
    expect(await askList({})).toHaveProperty("notice", "Not for this key.");

    await clearPairingState();
    expect((await askList({})).notice).toMatch(/^This plugin is not connected/);
  });
});

describe("the picked name", () => {
  const picked = rewards[27]!;

  it("is fetched for a key saved without it, kept, and written on the key", async () => {
    const settings = settingsFor(rewardStep, { reward_id: picked.value });
    const key = keyOnDeck(settings);
    await new RunStepAction().onWillAppear(key.event);

    expect(key.saved).toEqual([{ ...settings, names: { reward_id: "Reward 27" } }]);
    expect(key.titles).toEqual([undefined, "Reward 27"]);
    expect(bot.requests[0]?.url.searchParams.get("value")).toBe(picked.value);
  });

  it("shows on the key while the bot is away, without a request", async () => {
    await clearPairingState();
    const settings = settingsFor(rewardStep, { reward_id: picked.value });
    const key = keyOnDeck({ ...settings, names: { reward_id: "Reward 27" } });
    await new RunStepAction().onWillAppear(key.event);

    expect(key.titles).toEqual(["Reward 27"]);
    expect(key.saved).toEqual([]);
    expect(bot.requests).toEqual([]);
  });

  it("is not looked up for a template, and the key still runs", async () => {
    const key = keyOnDeck(settingsFor(rewardStep, { reward_id: "{args.1}" }));
    const plugin = new RunStepAction();
    await plugin.onWillAppear(key.event);
    await plugin.onKeyDown(key.event);

    expect(key.saved).toEqual([]);
    expect(bot.invokes[0]?.body).toHaveProperty("params", { reward_id: "{args.1}" });
  });
});

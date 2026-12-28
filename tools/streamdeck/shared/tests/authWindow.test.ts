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

import { describe, it, expect, vi, beforeAll, afterAll } from "vitest";
import http from "node:http";

const openedUrls: string[] = [];
vi.mock("open", () => ({
  default: vi.fn((url: string) => {
    openedUrls.push(url);
    return Promise.resolve();
  }),
}));

// authWindow.ts pulls in tokenStore.ts, which reads/writes global settings via the real SDK —
// that requires Stream Deck's own CLI handshake args, which don't exist outside the app. Fake the
// minimal surface the flow actually touches.
let fakeGlobalSettings: Record<string, unknown> = {};
vi.mock("@elgato/streamdeck", () => ({
  default: {
    logger: { info: vi.fn(), warn: vi.fn(), setLevel: vi.fn() },
    settings: {
      getGlobalSettings: vi.fn(() => Promise.resolve({ ...fakeGlobalSettings })),
      setGlobalSettings: vi.fn((next: Record<string, unknown>) => {
        fakeGlobalSettings = next;
        return Promise.resolve();
      }),
    },
  },
}));

let fakeBackend: http.Server;
let backendPort: number;

beforeAll(async () => {
  fakeBackend = http.createServer((req, res) => {
    if (req.url === "/automation/v1/pair/device/init" && req.method === "POST") {
      res.writeHead(200, { "Content-Type": "application/json" });
      res.end(
        JSON.stringify({
          status: "ok",
          data: {
            deviceCode: "dc-1",
            userCode: "ABCD-1234",
            verificationUri: "http://fake-backend/approve?code=ABCD-1234",
            expiresAt: new Date(Date.now() + 60000).toISOString(),
            pollIntervalSeconds: 1,
          },
        }),
      );
      return;
    }
    res.writeHead(404);
    res.end();
  });
  await new Promise<void>((resolve) => fakeBackend.listen(0, "127.0.0.1", resolve));
  backendPort = (fakeBackend.address() as { port: number }).port;
});

afterAll(() => {
  fakeBackend.close();
});

describe("auth window (spawned by the plugin itself, stream-deck.md D9 revised)", () => {
  it("serves a page with a host field and an Authorize button, and starts pairing when clicked", async () => {
    const { openAuthWindow } = await import("../src/authWindow.js");
    const onPaired = vi.fn();
    await openAuthWindow(onPaired);

    // A real browser window was opened, pointed at the plugin's own local page. A Stream Deck that runs on this PC
    // holds the first port, so the page is asked at the address that was opened, never at that plugin.
    const opened = openedUrls.find((u) => /127\.0\.0\.1:2161[7-9]|127\.0\.0\.1:21620/.test(u));
    expect(opened).toBeDefined();
    const ownPage = new URL(opened!).origin;

    const page = await fetch(`${ownPage}/`).then((r) => r.text());
    expect(page).toContain("Authorize");
    expect(page).toContain("localhost:5080"); // default host pre-filled

    const authorize = await fetch(`${ownPage}/authorize`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ host: `http://127.0.0.1:${backendPort}` }),
    }).then((r) => r.json());

    expect(authorize.ok).toBe(true);
    expect(authorize.userCode).toBe("ABCD-1234");
    expect(authorize.verificationUri).toContain("approve?code=ABCD-1234");

    // Clicking Authorize opens the backend's own approval page as the second tab.
    expect(openedUrls).toContain("http://fake-backend/approve?code=ABCD-1234");

    const status = await fetch(`${ownPage}/status`).then((r) => r.json());
    expect(status.phase).toBe("waiting");
  });
});

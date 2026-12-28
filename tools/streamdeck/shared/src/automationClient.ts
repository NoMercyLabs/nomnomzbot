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

import WebSocket from "ws";
import type { JsonObject } from "@elgato/utils";
import { getPairingState, setPairingState, clearPairingState, needsRefresh, isExpired, type PairingState } from "./tokenStore.js";

export interface NowPlayingPayload extends JsonObject {
  title: string | null;
  artist: string | null;
  durationMs: number;
  positionMs: number;
  isPlaying: boolean;
  shuffleEnabled: boolean;
  repeatMode: string;
  isSaved: boolean | null;
  serverTime: string;
  volumePercent: number;
  albumArtUrl: string | null;
  // Live per-action permissions from the provider (Spotify's actions.disallows): an ad break, a
  // restricted market, or a non-Premium account can block a control the provider generally supports.
  // Optional — an older backend build simply omits them, and every key treats "missing" as permitted.
  canSetShuffle?: boolean;
  canSetRepeat?: boolean;
  canSkipNext?: boolean;
  canSkipPrevious?: boolean;
  canSeek?: boolean;
  canPause?: boolean;
  canResume?: boolean;
}

/** `GET /automation/v1/info` — the channel a token is paired to. */
export interface AutomationInfoPayload extends JsonObject {
  channelId: string;
  channelName: string;
  provider: string;
  apiVersion: string;
}

export interface DevicePayload extends JsonObject {
  id: string;
  name: string;
  type: string;
  isActive: boolean;
  volumePercent: number | null;
}

export interface PlaylistPayload extends JsonObject {
  id: string;
  name: string;
  uri: string;
  trackCount: number;
  imageUrl: string | null;
}

export interface ObsScenePayload extends JsonObject {
  name: string;
  isCurrent: boolean;
}

export interface ObsInputPayload extends JsonObject {
  name: string;
  kind: string;
  muted: boolean | null;
  volumeDb: number | null;
}

export interface ObsSceneItemPayload extends JsonObject {
  sceneItemId: number;
  sourceName: string;
  enabled: boolean;
}

export interface ObsTransitionPayload extends JsonObject {
  name: string;
  isCurrent: boolean;
}

export interface ObsFilterPayload extends JsonObject {
  name: string;
  kind: string;
  enabled: boolean;
  index: number;
}

/** `obs.streaming.changed` push payload (S-STREAMDECK-OBS-REMAINDER) — mirrors
 * `AutomationObsStreamingStateDto` field-for-field. */
export interface ObsStreamingStatePayload extends JsonObject {
  active: boolean;
}

/** `obs.recording.changed` push payload — mirrors `AutomationObsRecordingStateDto`. */
export interface ObsRecordingStatePayload extends JsonObject {
  active: boolean;
  paused: boolean;
}

/** `obs.mute.changed` push payload — mirrors `AutomationObsMuteStateDto`. */
export interface ObsMuteStatePayload extends JsonObject {
  inputName: string;
  muted: boolean;
}

/** The one-shot seed read for streaming/recording tiles right after connecting, before the first
 * `obs.streaming.changed`/`obs.recording.changed` push arrives — mirrors `AutomationObsStateDto`. */
export interface ObsStatePayload extends JsonObject {
  streaming: boolean;
  recording: boolean;
  recordPaused: boolean;
}

/** A text the bot names by its key; `text` is set only for words a person wrote. */
export interface LocalizedTextPayload extends JsonObject {
  key: string;
  text?: string | null;
}

/** One field of a step — the part of `PipelineActionFieldDto` that a form needs. */
export interface StepFieldPayload extends JsonObject {
  name: string;
  kind: string;
  required: boolean;
  repeatable: boolean;
  options?: string[] | null;
  description?: LocalizedTextPayload | null;
  placeholder?: LocalizedTextPayload | null;
  /** The field also takes a template such as `{user}`. */
  templated?: boolean;
  /** Ask the choices by this name; missing on a text field, and on a bot from before pick lists. */
  optionsFrom?: string | null;
}

/** One thing a pick list offers — mirrors `PipelineOption`. */
export interface StepOptionPayload extends JsonObject {
  value: string;
  label: string;
  secondaryText?: string | null;
  /** Why the item cannot be picked now; missing when it can. */
  reason?: string | null;
}

/** Mirrors `PipelineOptionListResult`. */
export interface StepOptionPage extends JsonObject {
  sourceAvailable: boolean;
  unavailableReason?: string | null;
  items: StepOptionPayload[];
  totalCount: number;
}

export interface StepOptionQuery {
  search?: string;
  page?: number;
  pageSize?: number;
  /** A saved id: the answer holds only that item, so its name can be shown. */
  value?: string;
  /** Other fields of the step that narrow the list, by field name. */
  context?: Record<string, string>;
}

/** How a run ended, as far as the bot knew when it answered. A bot from before this sends none. */
export interface StepRunPayload extends JsonObject {
  outcome?: "done" | "failed" | "running" | null;
  reason?: string | null;
}

function optionQueryString(query: StepOptionQuery): string {
  const parts = new URLSearchParams();
  for (const name of ["search", "page", "pageSize", "value"] as const) {
    const value = query[name];
    if (value !== undefined && value !== "") parts.set(name, String(value));
  }
  for (const [name, value] of Object.entries(query.context ?? {})) {
    parts.append("context", `${name}=${value}`);
  }
  const text = parts.toString();
  return text === "" ? "" : `?${text}`;
}

/** One step this token may run now — mirrors `PipelineActionDescriptorDto`. */
export interface StepPayload extends JsonObject {
  type: string;
  category: LocalizedTextPayload;
  description: LocalizedTextPayload;
  fields: StepFieldPayload[];
}

/** The project-wide response envelope (StatusResponseDto&lt;T&gt;): {@code status: "ok"|"error"} +
 * {@code message} on failure. There is no {@code success} boolean or {@code errorCode} on the wire —
 * error KIND (expired token vs. forbidden vs. not found, …) is conveyed purely via HTTP status. */
interface StatusResponse<T> {
  status: string;
  data?: T;
  message?: string;
}

export class AutomationApiError extends Error {
  constructor(
    message: string,
    public readonly errorCode: string | undefined,
    /** The HTTP status of the answer; undefined when no request was sent. */
    public readonly status?: number,
  ) {
    super(message);
  }
}

/**
 * The plugin process's single connection to the Automation API (streamdeck-plugin.md P2/P6/P7):
 * one REST client (invoke + reads + self-refresh) and one WS subscription to `song.changed`, shared
 * by every action instance. Token lifecycle (D8) is handled transparently here — every REST call
 * refreshes proactively when needed and clears state on TOKEN_EXPIRED/TOKEN_REVOKED.
 */
/** How often to re-fetch now-playing as a fallback, independent of the WS push — long enough to be
 * cheap, short enough that a missed/dropped `song.changed` frame never leaves a key stale for long. */
const RESYNC_INTERVAL_MS = 15_000;

/** How long a REST call is allowed to hang before it's treated as failed. `fetch` has no default
 * timeout, so a connection that goes silently dead mid-request (machine sleep/wake, VPN toggle, a
 * NAT/firewall dropping an idle keep-alive with no RST) never resolves and never rejects — the
 * request just hangs forever, and every layer built on top of it (the resync fallback, token
 * refresh) hangs with it. This is what turned "the WS dropped" into "stuck until the plugin is
 * manually restarted": the fallback that was supposed to self-heal was itself capable of hanging
 * with no way out. */
const REQUEST_TIMEOUT_MS = 10_000;

/** How long the WS connection can go without ANY inbound frame (event, or the transport's own
 * ping/pong) before it's declared dead and force-reconnected. A half-dead TCP connection can sit
 * "open" from Node's point of view indefinitely — no `close`/`error` event ever fires — because
 * nothing at the OS or protocol layer guarantees a timely RST when a network path silently drops
 * packets. `ws` auto-answers server pings with no application code required, so any inbound frame
 * (a real event OR a bare ping) resets this watchdog; only true silence trips it. Comfortably under
 * the server's own idle keep-alive cadence so this fires first. */
const WS_IDLE_TIMEOUT_MS = 45_000;

/** Timing knobs, injectable so tests can prove the watchdog/timeout behavior at real (fast) speed
 * instead of waiting out production-length windows. The exported singleton below uses the real
 * defaults; only tests construct an {@link AutomationClient} directly with shorter ones. */
export interface AutomationClientTiming {
  requestTimeoutMs: number;
  wsIdleTimeoutMs: number;
  wsWatchdogIntervalMs: number;
}

const DEFAULT_TIMING: AutomationClientTiming = {
  requestTimeoutMs: REQUEST_TIMEOUT_MS,
  wsIdleTimeoutMs: WS_IDLE_TIMEOUT_MS,
  wsWatchdogIntervalMs: 5_000,
};

export class AutomationClient {
  private ws: WebSocket | null = null;
  private reconnectDelayMs = 1000;
  private resyncTimer: ReturnType<typeof setInterval> | null = null;
  private wsWatchdogTimer: ReturnType<typeof setInterval> | null = null;
  private wsLastActivityAt = 0;
  private nowPlayingListeners = new Set<(payload: NowPlayingPayload) => void>();
  private obsStreamingListeners = new Set<(payload: ObsStreamingStatePayload) => void>();
  private obsRecordingListeners = new Set<(payload: ObsRecordingStatePayload) => void>();
  private obsMuteListeners = new Set<(payload: ObsMuteStatePayload) => void>();
  private disconnectListeners = new Set<() => void>();
  private readonly timing: AutomationClientTiming;

  constructor(timing: Partial<AutomationClientTiming> = {}) {
    this.timing = { ...DEFAULT_TIMING, ...timing };
  }

  async isPaired(): Promise<boolean> {
    return (await getPairingState()) !== null;
  }

  onNowPlaying(listener: (payload: NowPlayingPayload) => void): void {
    this.nowPlayingListeners.add(listener);
  }

  /** S-STREAMDECK-OBS-REMAINDER: fired on every `obs.streaming.changed` push. */
  onObsStreamingState(listener: (payload: ObsStreamingStatePayload) => void): void {
    this.obsStreamingListeners.add(listener);
  }

  /** Fired on every `obs.recording.changed` push. */
  onObsRecordingState(listener: (payload: ObsRecordingStatePayload) => void): void {
    this.obsRecordingListeners.add(listener);
  }

  /** Fired on every `obs.mute.changed` push (one audio input's mute state). */
  onObsMuteState(listener: (payload: ObsMuteStatePayload) => void): void {
    this.obsMuteListeners.add(listener);
  }

  /** The channel this token is paired to (`GET /automation/v1/info`). */
  async getInfo(): Promise<AutomationInfoPayload> {
    return this.request<AutomationInfoPayload>("GET", "/automation/v1/info");
  }

  /** Forgets the pairing and closes the live stream; its reconnect finds no pairing and stays down. */
  async unpair(): Promise<void> {
    await clearPairingState();
    this.ws?.close();
  }

  /** Fired when pairing is lost (hard expiry / revocation) so keys can revert to "not connected". */
  onDisconnected(listener: () => void): void {
    this.disconnectListeners.add(listener);
  }

  /**
   * `POST /automation/v1/invoke` resolves a PIPELINE by id/name (automation-api.md §3
   * `AutomationInvokeRequest`), not a raw action type — there is no "run this one action directly"
   * endpoint. This client invokes by NAME, assuming a pipeline named identically to `actionType`
   * (e.g. "music_play_pause") exists on the broadcaster's channel with exactly that one music_* step.
   * The backend auto-provisions one such pipeline per registered music_* action the first time a
   * device pairs with `Device.Kind === "streamdeck"` (AutomationPairingService), so a fresh install
   * needs zero manual dashboard setup.
   */
  async invoke(actionType: string, params: Record<string, unknown> = {}): Promise<void> {
    await this.request("POST", "/automation/v1/invoke", {
      pipelineName: actionType,
      variables: Object.fromEntries(Object.entries(params).map(([k, v]) => [k, String(v)])),
    });
  }

  /** The steps this token may run now, with the fields of each. */
  async getSteps(): Promise<StepPayload[]> {
    return this.request<StepPayload[]>("GET", "/automation/v1/steps");
  }

  /** The choices of a step field; `optionsFrom` comes from that field. An older bot answers 404. */
  async getStepOptions(optionsFrom: string, query: StepOptionQuery = {}): Promise<StepOptionPage> {
    const kind = encodeURIComponent(optionsFrom);
    const path = `/automation/v1/steps/options/${kind}${optionQueryString(query)}`;
    return this.request<StepOptionPage>("GET", path);
  }

  /** Runs one step and waits a few seconds for its end. Unlike {@link invoke}, a number, switch or
   * list keeps its own type. */
  async runStep(actionType: string, params: JsonObject): Promise<StepRunPayload> {
    const body = { kind: "action", actionType, params, waitForOutcome: true };
    return this.request<StepRunPayload>("POST", "/automation/v1/invoke", body);
  }

  async getNowPlaying(): Promise<NowPlayingPayload> {
    return this.request<NowPlayingPayload>("GET", "/automation/v1/music/now-playing");
  }

  async getDevices(): Promise<DevicePayload[]> {
    return this.request<DevicePayload[]>("GET", "/automation/v1/music/devices");
  }

  async getPlaylists(limit = 20, offset = 0): Promise<PlaylistPayload[]> {
    return this.request<PlaylistPayload[]>(
      "GET",
      `/automation/v1/music/playlists?limit=${limit}&offset=${offset}`,
    );
  }

  /** S-STREAMDECK-OBS-REMAINDER: the scene list for the Switch Scene property inspector's dropdown
   * (replaces the free-text scene name field). Mirrors {@link getDevices}/{@link getPlaylists}. */
  async getObsScenes(): Promise<ObsScenePayload[]> {
    return this.request<ObsScenePayload[]>("GET", "/automation/v1/obs/scenes");
  }

  /** The input list for the Toggle Mute property inspector's dropdown (replaces the free-text input
   * name field). */
  async getObsInputs(): Promise<ObsInputPayload[]> {
    return this.request<ObsInputPayload[]>("GET", "/automation/v1/obs/inputs");
  }

  /** S-STREAMDECK-OBS-REMAINDER: the items placed in one scene, for the Set Source Visibility
   * property inspector's dependent source dropdown (fetched after a scene is chosen). */
  async getObsSceneItems(sceneName: string): Promise<ObsSceneItemPayload[]> {
    return this.request<ObsSceneItemPayload[]>(
      "GET",
      `/automation/v1/obs/scene-items?sceneName=${encodeURIComponent(sceneName)}`,
    );
  }

  /** The scene transition list for the Transition property inspector's dropdown. */
  async getObsSceneTransitions(): Promise<ObsTransitionPayload[]> {
    return this.request<ObsTransitionPayload[]>("GET", "/automation/v1/obs/scene-transitions");
  }

  /** The filters on one source, for the Filter property inspector's dependent filter dropdown
   * (fetched after a source is chosen). */
  async getObsSourceFilters(sourceName: string): Promise<ObsFilterPayload[]> {
    return this.request<ObsFilterPayload[]>(
      "GET",
      `/automation/v1/obs/source-filters?sourceName=${encodeURIComponent(sourceName)}`,
    );
  }

  /** S-STREAMDECK-OBS-REMAINDER: live streaming/recording state — the seed read
   * {@link resyncObsState} makes right after connecting, before the first
   * `obs.streaming.changed`/`obs.recording.changed` push arrives. */
  async getObsState(): Promise<ObsStatePayload> {
    return this.request<ObsStatePayload>("GET", "/automation/v1/obs/state");
  }

  /** Connects (or reconnects) the WS subscription for `song.changed`. Idempotent.
   *
   * A key rendered before the first `song.changed` frame arrives (e.g. right after pairing, or a
   * key that appears while nothing on Spotify happens to be changing) would otherwise sit on its
   * default icon forever — nothing has "changed" yet from the WS's point of view. So every
   * (re)connect seeds state with one real GET, and a periodic resync (independent of any single
   * missed/dropped event) keeps it honest afterward. */
  async connectStream(): Promise<void> {
    const state = await getPairingState();
    if (!state || this.ws) return;

    const wsUrl = state.backendUrl.replace(/^http/, "ws") + "/automation/v1/stream";
    const socket = new WebSocket(wsUrl);
    this.ws = socket;
    this.wsLastActivityAt = Date.now();

    socket.on("open", () => {
      this.reconnectDelayMs = 1000;
      socket.send(JSON.stringify({ op: "authenticate", id: "auth", token: state.token }));
      // S-STREAMDECK-OBS-REMAINDER: the OBS live-state events ride the same subscription as
      // `song.changed` — harmless to request in a music-only or OBS-only install, since a plugin
      // process with no listener registered for a given payload simply never reads it.
      socket.send(
        JSON.stringify({
          op: "subscribe",
          id: "sub",
          events: ["song.changed", "obs.streaming.changed", "obs.recording.changed", "obs.mute.changed"],
        }),
      );
      void this.resyncNowPlaying();
      void this.resyncObsState();
      this.startResyncTimer();
      this.startWsWatchdog(socket);
    });
    // Any inbound frame proves the connection is alive — including the bare pings `ws` answers on
    // its own — so both are tracked here as watchdog activity, not just real event frames.
    socket.on("ping", () => {
      this.wsLastActivityAt = Date.now();
    });
    socket.on("message", (raw: WebSocket.RawData) => {
      this.wsLastActivityAt = Date.now();
      try {
        // automation-api.md §4.2: a pushed event frame is {op:"event", type, data}, NOT the
        // {event, payload} shape this used to check — which meant song.changed pushes were parsed
        // but never matched, and every "live" update actually came from the periodic REST resync.
        const msg = JSON.parse(raw.toString()) as { op?: string; type?: string; data?: unknown };
        if (msg.op !== "event" || !msg.data) return;
        switch (msg.type) {
          case "song.changed": {
            const payload = msg.data as NowPlayingPayload;
            for (const listener of this.nowPlayingListeners) listener(payload);
            break;
          }
          case "obs.streaming.changed": {
            const payload = msg.data as ObsStreamingStatePayload;
            for (const listener of this.obsStreamingListeners) listener(payload);
            break;
          }
          case "obs.recording.changed": {
            const payload = msg.data as ObsRecordingStatePayload;
            for (const listener of this.obsRecordingListeners) listener(payload);
            break;
          }
          case "obs.mute.changed": {
            const payload = msg.data as ObsMuteStatePayload;
            for (const listener of this.obsMuteListeners) listener(payload);
            break;
          }
        }
      } catch {
        // malformed frame — ignore, the next one will be fine
      }
    });
    socket.on("close", () => {
      this.ws = null;
      this.stopResyncTimer();
      this.stopWsWatchdog();
      setTimeout(() => void this.connectStream(), this.reconnectDelayMs);
      this.reconnectDelayMs = Math.min(this.reconnectDelayMs * 2, 30_000);
    });
    socket.on("error", () => socket.close());
  }

  /** One-shot GET fallback for whenever a `song.changed` push can't be relied on. Silent on failure
   * (not paired, transient network blip) — the next scheduled resync or the next real event covers it. */
  private async resyncNowPlaying(): Promise<void> {
    const payload = await this.getNowPlaying().catch(() => null);
    if (!payload) return;
    for (const listener of this.nowPlayingListeners) listener(payload);
  }

  /** One-shot GET fallback for the OBS live-state tiles, mirroring {@link resyncNowPlaying} — skipped
   * entirely when nothing is listening (a music-only install never has OBS listeners registered), so
   * this never adds request noise to a process that has no OBS tile at all. */
  private async resyncObsState(): Promise<void> {
    if (this.obsStreamingListeners.size > 0 || this.obsRecordingListeners.size > 0) {
      const state = await this.getObsState().catch(() => null);
      if (state) {
        for (const listener of this.obsStreamingListeners) listener({ active: state.streaming });
        for (const listener of this.obsRecordingListeners)
          listener({ active: state.recording, paused: state.recordPaused });
      }
    }
    if (this.obsMuteListeners.size > 0) {
      const inputs = await this.getObsInputs().catch(() => []);
      for (const input of inputs) {
        if (input.muted === null) continue;
        for (const listener of this.obsMuteListeners)
          listener({ inputName: input.name, muted: input.muted });
      }
    }
  }

  private startResyncTimer(): void {
    this.stopResyncTimer();
    this.resyncTimer = setInterval(() => {
      void this.resyncNowPlaying();
      void this.resyncObsState();
    }, RESYNC_INTERVAL_MS);
  }

  private stopResyncTimer(): void {
    if (this.resyncTimer) clearInterval(this.resyncTimer);
    this.resyncTimer = null;
  }

  /** Declares the socket dead and forces it closed once it's gone `WS_IDLE_TIMEOUT_MS` without any
   * inbound frame — `terminate()`, not `close()`, because a half-dead connection may never complete
   * a graceful close handshake either; only `terminate()` guarantees the `close` event fires so the
   * existing reconnect-with-backoff logic actually runs. Checked on a short interval rather than one
   * timer per expected ping so a single missed ping doesn't itself trip a reconnect — only sustained
   * silence does. */
  private startWsWatchdog(socket: WebSocket): void {
    this.stopWsWatchdog();
    this.wsWatchdogTimer = setInterval(() => {
      if (Date.now() - this.wsLastActivityAt > this.timing.wsIdleTimeoutMs) {
        socket.terminate();
      }
    }, this.timing.wsWatchdogIntervalMs);
  }

  private stopWsWatchdog(): void {
    if (this.wsWatchdogTimer) clearInterval(this.wsWatchdogTimer);
    this.wsWatchdogTimer = null;
  }

  /** D7/D8 startup + daily check: proactively refresh under the threshold, react to hard expiry. */
  async ensureFreshToken(): Promise<void> {
    const state = await getPairingState();
    if (!state) return;
    if (isExpired(state)) {
      await clearPairingState();
      for (const listener of this.disconnectListeners) listener();
      return;
    }
    if (needsRefresh(state)) {
      await this.refreshToken(state);
    }
  }

  private async refreshToken(state: PairingState): Promise<void> {
    try {
      const response = await fetch(`${state.backendUrl}/automation/v1/refresh`, {
        method: "POST",
        headers: { Authorization: `Bearer ${state.token}` },
        signal: AbortSignal.timeout(this.timing.requestTimeoutMs),
      });
      const body = (await response.json()) as StatusResponse<{
        secret: string;
        token: { expiresAt: string };
      }>;
      if (!response.ok || body.status !== "ok" || !body.data) return;
      await setPairingState({
        ...state,
        token: body.data.secret,
        tokenExpiresAt: body.data.token.expiresAt,
      });
    } catch {
      // network hiccup — the next hourly check retries; the token is still valid until it isn't
    }
  }

  private async request<T>(method: "GET" | "POST", path: string, body?: unknown): Promise<T> {
    const state = await getPairingState();
    if (!state) throw new AutomationApiError("Not paired.", "NOT_PAIRED");

    const response = await fetch(`${state.backendUrl}${path}`, {
      method,
      headers: {
        Authorization: `Bearer ${state.token}`,
        "Content-Type": "application/json",
      },
      body: body ? JSON.stringify(body) : undefined,
      signal: AbortSignal.timeout(this.timing.requestTimeoutMs),
    });
    const parsed = (await response.json().catch(() => null)) as StatusResponse<T> | null;

    // Error KIND is conveyed by HTTP status alone (BaseController.ResultResponse) — 401 is the only
    // one that means "this token is dead", whatever server-internal reason caused it.
    if (response.status === 401) {
      await clearPairingState();
      for (const listener of this.disconnectListeners) listener();
      throw new AutomationApiError(parsed?.message ?? "Token no longer valid.", undefined, response.status);
    }
    if (!response.ok || parsed?.status !== "ok") {
      throw new AutomationApiError(
        parsed?.message ?? `Request failed (${response.status}).`,
        undefined,
        response.status,
      );
    }
    return parsed.data as T;
  }
}

export const automationClient = new AutomationClient();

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

using System.Text;
using NomNomzBot.Application.Abstractions.Pipeline;

namespace NomNomzBot.Infrastructure.DevPlatform;

/// <summary>
/// The single authored source-of-truth for the SDK's <b>fixed</b> runtime surface (dev-platform.md §3.1) — the
/// globals each context actually has. Script: the <c>bot</c> facade plus the <c>nnz</c> batteries and
/// <c>nnz.api.*</c> wrappers that <c>JintScriptExecutor</c>'s bootstrap builds. Widget: <c>window.NomNomz</c> from
/// <c>OverlaySdkController</c>'s served SDK plus the <c>WIDGET_*</c> config globals <c>OverlayHostController</c>
/// injects into the page. Unlike the event map (100%-reflected from the C# event records) there is nothing here to
/// reflect — the JS is the contract — so this surface is declared by hand.
/// <para>
/// Hand-authoring is only drift-free when it is <b>enforced</b>, and for a long time it was not: the script context
/// declared an <c>nnz.on/once/off</c> that never existed and omitted the <c>bot</c> global entirely. Two tests now
/// hold the claim up. <c>SdkScriptSurfaceDriftTests</c> runs the real bootstrap in the real hardened Jint engine and
/// fails on any global or top-level member this file declares-but-the-runtime-lacks, or the runtime-has-but-this-file
/// omits. <c>OverlaySdkSurfaceDriftTests</c> (Api.Tests) does the same against the served overlay SDK and the
/// injected page config. Change the JS and those tests name the member to change here.
/// </para>
/// The event codegen is untouched by this class. The write/privileged api (<c>chat</c>, <c>http</c>,
/// <c>music.queue</c>, <c>storage</c>, <c>tts</c>, <c>widget</c>, <c>reward</c>, <c>schedule</c>) exists only in the
/// script sandbox; a widget has no host bridge at all, so it gets no <c>nnz</c>.
/// </summary>
internal static class SdkRuntimeSurface
{
    /// <summary>
    /// The supporting payload interfaces the <c>nnz.api.*</c> methods return (the public projections the host
    /// bridge emits — no PII). Script-only, like the api itself. Named <c>NnzApi*</c> so they never collide with a
    /// reflected event payload interface.
    /// </summary>
    public static string ScriptApiInterfaces()
    {
        StringBuilder sb = new();
        sb.AppendLine("interface NnzApiUser {");
        sb.AppendLine("  /** The viewer's internal id. */");
        sb.AppendLine("  id: string;");
        sb.AppendLine("  /** The viewer's login name. */");
        sb.AppendLine("  username: string;");
        sb.AppendLine("  /** The viewer's display name as shown in chat. */");
        sb.AppendLine("  displayName: string;");
        sb.AppendLine(
            "  /** The URL of the viewer's profile picture. Absent when they have none. */"
        );
        sb.AppendLine("  avatarUrl?: string;");
        sb.AppendLine("  /** The 7TV paint this viewer wears; absent when they wear none. */");
        sb.AppendLine("  paint?: NnzApiPaint;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/** A 7TV name paint, ready to apply as CSS. */");
        sb.AppendLine("interface NnzApiPaint {");
        sb.AppendLine(
            "  /** The CSS background image of the paint. Absent when the paint sets none. */"
        );
        sb.AppendLine("  backgroundImage?: string;");
        sb.AppendLine("  /** The CSS text color of the paint. Absent when the paint sets none. */");
        sb.AppendLine("  color?: string;");
        sb.AppendLine(
            "  /** The CSS text shadow of the paint. Absent when the paint sets none. */"
        );
        sb.AppendLine("  textShadow?: string;");
        sb.AppendLine("  /** True when the paint is an image only. */");
        sb.AppendLine("  isImageOnly: boolean;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzApiTrack {");
        sb.AppendLine("  /** The track title. */");
        sb.AppendLine("  track: string;");
        sb.AppendLine("  /** The artist name. */");
        sb.AppendLine("  artist: string;");
        sb.AppendLine("  /** The album name. null when it is not known. */");
        sb.AppendLine("  album: string | null;");
        sb.AppendLine("  /** The length of the track, in ms. */");
        sb.AppendLine("  durationMs: number;");
        sb.AppendLine("  /** How far into the track the playback is, in ms. */");
        sb.AppendLine("  progressMs: number;");
        sb.AppendLine("  /** True while the track plays. False when it is paused. */");
        sb.AppendLine("  isPlaying: boolean;");
        sb.AppendLine("  /** Who requested the track. null when nobody requested it. */");
        sb.AppendLine("  requestedBy: string | null;");
        sb.AppendLine("  /** The music service that plays the track. */");
        sb.AppendLine("  provider: string;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/** What nnz.api.tts.speak returns on a dispatched utterance. */");
        sb.AppendLine("interface NnzApiTtsResult {");
        sb.AppendLine("  /** The id of the voice that speaks the line. */");
        sb.AppendLine("  voiceId: string;");
        sb.AppendLine("  /** How many characters TTS accepted for the line. */");
        sb.AppendLine("  characterCount: number;");
        sb.AppendLine(
            "  /** How long the line takes to play, in ms. 0 in a test run, where nothing is synthesized. */"
        );
        sb.AppendLine("  durationMs: number;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/** One part of nnz.api.tts.speakSequence. */");
        sb.AppendLine("interface NnzApiTtsSegment {");
        sb.AppendLine("  /** The words to speak. Required. */");
        sb.AppendLine("  text: string;");
        sb.AppendLine("  /** The voice id for this part. Leave out to use the normal voice. */");
        sb.AppendLine("  voice?: string;");
        sb.AppendLine("  /** Speaking-rate change in percent, for example -20. */");
        sb.AppendLine("  rate?: number;");
        sb.AppendLine("  /** Pitch change in percent, for example 10. */");
        sb.AppendLine("  pitch?: number;");
        sb.AppendLine(
            "  /** Silence after this part, 0 to 10000 ms. Ignored after the last part. */"
        );
        sb.AppendLine("  breakAfterMs?: number;");
        sb.AppendLine("  /** Loudness change in percent, for example 20. */");
        sb.AppendLine("  volume?: number;");
        sb.AppendLine(
            "  /** Speak this block with stress. A voice service that cannot stress speaks it plain. */"
        );
        sb.AppendLine("  stress?: boolean;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** A pause block of nnz.api.tts.speakSequence: silence after the block before it. */"
        );
        sb.AppendLine("interface NnzApiTtsPause {");
        sb.AppendLine("  /** The silence, 0 to 10000 ms. */");
        sb.AppendLine("  pause: number;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/** A channel-point reward as nnz.api.reward.get returns it. */");
        sb.AppendLine("interface NnzApiReward {");
        sb.AppendLine("  /** The reward's id. */");
        sb.AppendLine("  id: string;");
        sb.AppendLine("  /** The reward's title as viewers see it. */");
        sb.AppendLine("  title: string;");
        sb.AppendLine("  /** The cost in channel points. */");
        sb.AppendLine("  cost: number;");
        sb.AppendLine(
            "  /** The text viewers see when they redeem it. null when the reward has none. */"
        );
        sb.AppendLine("  prompt: string | null;");
        sb.AppendLine("  /** True when viewers can see the reward. */");
        sb.AppendLine("  isEnabled: boolean;");
        sb.AppendLine("  /** True when the reward is paused and cannot be redeemed. */");
        sb.AppendLine("  isPaused: boolean;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** The patch nnz.api.reward.update applies — only the fields you set change. */"
        );
        sb.AppendLine("interface NnzApiRewardPatch {");
        sb.AppendLine("  /** A new title. Leave it out to keep the current one. */");
        sb.AppendLine("  title?: string;");
        sb.AppendLine(
            "  /** A new cost in channel points. Leave it out to keep the current one. */"
        );
        sb.AppendLine("  cost?: number;");
        sb.AppendLine("  /** A new prompt text. Leave it out to keep the current one. */");
        sb.AppendLine("  prompt?: string;");
        sb.AppendLine("  /** Show or hide the reward. Leave it out to keep the current state. */");
        sb.AppendLine("  isEnabled?: boolean;");
        sb.AppendLine(
            "  /** Pause or resume the reward. Leave it out to keep the current state. */"
        );
        sb.AppendLine("  isPaused?: boolean;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** A viewer's channel stats as nnz.api.stats.viewer returns them (zeros for a never-seen viewer). */"
        );
        sb.AppendLine("interface NnzApiViewerStats {");
        sb.AppendLine(
            "  /** How many chat messages the viewer sent. 0 for a viewer never seen. */"
        );
        sb.AppendLine("  messages: number;");
        sb.AppendLine(
            "  /** How long the viewer watched, in seconds. 0 for a viewer never seen. */"
        );
        sb.AppendLine("  watchtimeSeconds: number;");
        sb.AppendLine(
            "  /** The date the viewer was first seen, as yyyy-MM-dd. null for a viewer never seen. */"
        );
        sb.AppendLine("  firstSeen: string | null;");
        sb.AppendLine("  /** How many rewards the viewer redeemed. 0 for a viewer never seen. */");
        sb.AppendLine("  redemptions: number;");
        sb.AppendLine("  /** How many songs the viewer requested. 0 for a viewer never seen. */");
        sb.AppendLine("  songRequests: number;");
        sb.AppendLine("  /** How many commands the viewer used. 0 for a viewer never seen. */");
        sb.AppendLine("  commands: number;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/** A viewer's assigned TTS voice as nnz.api.tts.getVoice returns it. */");
        sb.AppendLine("interface NnzApiTtsVoice {");
        sb.AppendLine("  /** The id of the viewer's assigned voice. */");
        sb.AppendLine("  voiceId: string;");
        sb.AppendLine("  /** The name of the assigned voice as shown in the dashboard. */");
        sb.AppendLine("  displayName: string;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/** A Twitch account as nnz.api.user.lookup returns it. */");
        sb.AppendLine("interface NnzApiTwitchUser {");
        sb.AppendLine("  /** The Twitch user id. */");
        sb.AppendLine("  id: string;");
        sb.AppendLine("  /** The lower-case Twitch login. */");
        sb.AppendLine("  login: string;");
        sb.AppendLine("  /** The name with its capital letters, as Twitch shows it. */");
        sb.AppendLine("  displayName: string;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** One voice of the TTS catalogue as nnz.api.tts.listVoices returns it. */"
        );
        sb.AppendLine("interface NnzApiTtsVoiceOption {");
        sb.AppendLine("  /** The id to give to tts.speak or tts.setVoice. */");
        sb.AppendLine("  voiceId: string;");
        sb.AppendLine("  /** The name of the voice as shown in the dashboard. */");
        sb.AppendLine("  displayName: string;");
        sb.AppendLine("  /** The locale of the voice, for example en-US. */");
        sb.AppendLine("  locale: string;");
        sb.AppendLine("  /** The gender of the voice as the catalogue states it. */");
        sb.AppendLine("  gender: string;");
        sb.Append('}');
        return sb.ToString();
    }

    /// <summary>
    /// Every global the Jint sandbox actually exposes to a user script: the <c>bot</c> facade and the <c>nnz</c>
    /// SDK, in the order the bootstrap defines them. There is no event bus in the sandbox — a script is invoked by
    /// the <c>run_code</c> pipeline action with args + variables — so no <c>on/once/off</c> is declared.
    /// </summary>
    public static string ScriptGlobals(
        IReadOnlyList<string>? triggerKeys = null,
        string settingsType = "Record<string, NnzOpenSettingValue>"
    )
    {
        StringBuilder sb = new();
        AppendBotFacade(sb, triggerKeys);
        sb.AppendLine();
        AppendBatteryInterfaces(sb);
        AppendApiInterfaces(sb);
        AppendSettingsDeclarationTypes(sb);
        sb.AppendLine("declare const nnz: {");
        sb.AppendLine(
            "  /** The settings the streamer chose in this script's generated form, over the defaults it declares. Read only. */"
        );
        sb.AppendLine($"  readonly settings: Readonly<{settingsType}>;");
        sb.AppendLine(
            "  /** Declares this script's settings form from its own code. The bot reads the object literal when it saves the script"
        );
        sb.AppendLine(
            "   *  and never runs it, so write plain values only (no variables or calls). Returns the settings, typed from the fields. */"
        );
        sb.AppendLine(
            "  defineSettings<const D extends NnzSettingsDeclaration>(declaration: D): Readonly<NnzDeclaredSettings<D>>;"
        );
        sb.AppendLine(
            "  /** The error of this script's last failed host call. null when it did not fail. Needs no grant. */"
        );
        sb.AppendLine("  readonly lastError: NnzApiError | null;");
        sb.AppendLine("  /** Unit conversion. */");
        sb.AppendLine("  units: NnzUnits;");
        sb.AppendLine("  /** Date and time helpers. */");
        sb.AppendLine("  time: NnzTime;");
        sb.AppendLine("  /** Number helpers. */");
        sb.AppendLine("  math: NnzMath;");
        sb.AppendLine("  /** Text helpers. */");
        sb.AppendLine("  str: NnzStr;");
        sb.AppendLine("  /** JSON helpers that never throw. */");
        sb.AppendLine("  json: NnzJson;");
        sb.AppendLine("  /** Random value helpers. */");
        sb.AppendLine("  random: NnzRandom;");
        sb.AppendLine(
            "  /** Renders a template, with any of the template helpers, for this channel. */"
        );
        sb.AppendLine("  template: NnzTemplate;");
        sb.AppendLine(
            "  /** The calls to the bot: chat, music, storage, TTS, rewards and more. Each call needs its grant. */"
        );
        sb.AppendLine("  api: NnzApi;");
        sb.Append("};");
        return sb.ToString();
    }

    /// <summary>
    /// Every global a widget page actually has: <c>window.NomNomz</c> (the overlay SDK) and the five
    /// <c>WIDGET_SETTINGS</c> and <c>WIDGET_EVENT_SUBSCRIPTIONS</c> values the host page injects before the bundle
    /// runs. The widget's id, name and token are the SDK's: <c>NomNomz.widget</c> and the SDK's own requests, so
    /// the token is never declared to widget code. A widget has no capability broker, so
    /// none of the <c>nnz</c> batteries or <c>nnz.api.*</c> wrappers exist here.
    /// </summary>
    public static string WidgetGlobals(
        string? customPayloadName = null,
        string settingsType = "Record<string, NnzOpenSettingValue>"
    )
    {
        StringBuilder sb = new();
        sb.AppendLine("/**");
        sb.AppendLine(
            " * The overlay SDK global, served as /overlay/sdk.js and installed before the widget bundle"
        );
        sb.AppendLine(" * runs. Event names are this widget's OWN subscription keys (see");
        sb.AppendLine(
            " * WIDGET_EVENT_SUBSCRIPTIONS) — e.g. 'follow', 'tts_speak' — not the NnzEventMap wire names."
        );
        sb.AppendLine(" * Every registration returns the SDK, so calls chain.");
        sb.AppendLine(" */");
        sb.AppendLine(
            "/** Says whether an event is a live one or a replay of a remembered one sent on join. */"
        );
        sb.AppendLine("interface NnzEventMeta {");
        sb.AppendLine(
            "  /** True for a seed frame the bot replays on join; false for a live event. */"
        );
        sb.AppendLine("  replay: boolean;");
        sb.AppendLine(
            "  /** ISO time the replayed event really happened. Set only when replay is true. */"
        );
        sb.AppendLine("  occurredAt?: string;");
        sb.AppendLine(
            "  /** True for a dashboard test fire: show it, but never keep it as the widget's value or count. */"
        );
        sb.AppendLine("  test?: boolean;");
        sb.AppendLine("}");
        sb.AppendLine();
        AppendSettingsDeclarationTypes(sb);
        sb.AppendLine("interface NnzOverlaySdk {");
        AppendEventMethods(sb, customPayloadName);
        sb.AppendLine(
            "  /** Fires immediately with the injected settings, then again on every dashboard change. */"
        );
        sb.AppendLine($"  onSettings(handler: (settings: {settingsType}) => void): NnzOverlaySdk;");
        sb.AppendLine(
            "  /** Declares this widget's settings form from its own code, with no gallery link and no settings.json. The bot reads"
        );
        sb.AppendLine(
            "   *  the object literal when it builds the widget and never runs it, so write plain values only (no variables or calls)."
        );
        sb.AppendLine(
            "   *  Returns the injected settings, typed from the declared fields. It is one object for the widget's life: a"
        );
        sb.AppendLine(
            "   *  change on the dashboard updates it in place, like a Vue prop, and onSettings handlers run after. */"
        );
        sb.AppendLine(
            "  defineSettings<const D extends NnzSettingsDeclaration>(declaration: D): NnzDeclaredSettings<D>;"
        );
        sb.AppendLine(
            "  /** Logs the message and reports it to the server as a widget runtime error. */"
        );
        sb.AppendLine("  reportError(message: string): void;");
        sb.AppendLine(
            "  /** The link of an image or sound in this widget's own files, by its path: asset('assets/qr.png')."
        );
        sb.AppendLine(
            "   *  A file the widget does not have gives an empty text and a widget runtime error. */"
        );
        sb.AppendLine("  asset(path: string): string;");
        sb.AppendLine(
            "  /** The address of an image through the overlay image endpoint: a WebP at twice cssPx, the width the element is drawn at."
        );
        sb.AppendLine(
            "   *  Returns url unchanged when it is empty, data:, blob:, an .svg, not https, or already optimized. Use it for every img src. */"
        );
        sb.AppendLine("  image(url: string | null | undefined, cssPx: number): string;");
        sb.AppendLine(
            "  /** A YouTube player page tells the bot what it plays: state is 'PLAYING', 'PAUSED' or 'ENDED', positionMs the"
        );
        sb.AppendLine(
            "   *  playhead in milliseconds. Resolves true when the bot accepted it; rejects when the overlay is offline. */"
        );
        sb.AppendLine(
            "  reportYouTubePlayerState(videoId: string, state: string, positionMs: number): Promise<boolean>;"
        );
        sb.AppendLine(
            "  /** The media-share page tells the bot what its player does: state is 'idle', 'playing', 'paused', 'ended' or"
        );
        sb.AppendLine(
            "   *  'error'; an ended or error report moves the queue on. Resolves true when the bot accepted it. */"
        );
        sb.AppendLine(
            "  reportMediaSharePlayerState(requestId: string | null, state: string, positionSeconds: number, durationSeconds: number, volume: number): Promise<boolean>;"
        );
        sb.AppendLine("  /** The settings of this widget, as the streamer saved them. */");
        sb.AppendLine($"  readonly settings: {settingsType};");
        sb.AppendLine("  readonly actions: NnzOverlayActions;");
        sb.AppendLine(
            "  /** Snapshots of the channel's state. The SDK sends the overlay token itself. */"
        );
        sb.AppendLine("  readonly data: NnzOverlayData;");
        sb.AppendLine("  readonly spotify: NnzOverlaySpotify;");
        sb.AppendLine(
            "  /** Renders a template, with any of the template helpers, for this channel. */"
        );
        sb.AppendLine("  readonly template: NnzOverlayTemplate;");
        sb.AppendLine("  /** Who this page is. */");
        sb.AppendLine("  readonly widget: NnzOverlayWidget;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzMusicQueueItem {");
        sb.AppendLine("  trackName: string;");
        sb.AppendLine("  artist: string;");
        sb.AppendLine("  imageUrl: string | null;");
        sb.AppendLine("  durationMs: number;");
        sb.AppendLine("  requestedBy: string | null;");
        sb.AppendLine("  cost: number;");
        sb.AppendLine("  code: string;");
        sb.AppendLine("  inFlight: boolean;");
        sb.AppendLine("}");
        sb.AppendLine();
        AppendDropPackTypes(sb);
        sb.AppendLine(
            "/** Reads of the channel's current state. Each rejects when the request fails. */"
        );
        sb.AppendLine("interface NnzOverlayData {");
        sb.AppendLine(
            "  /** The track playing now, or null when nothing plays. Use it on mount, before the next music.nowPlaying event. */"
        );
        sb.AppendLine("  nowPlaying(): Promise<NnzWidgetEventMap['music.nowPlaying'] | null>;");
        sb.AppendLine("  /** The playback queue, without the track playing now. */");
        sb.AppendLine("  queue(): Promise<NnzMusicQueueItem[]>;");
        sb.AppendLine(
            "  /** One value from the channel's script storage, or null when the key has no value. */"
        );
        sb.AppendLine("  storage(key: string): Promise<string | null>;");
        sb.AppendLine(
            "  /** Any metrics of one stream, by key. Rejects on an unknown key or when the channel has no such stream. */"
        );
        sb.AppendLine(
            "  streamStats<K extends NnzStreamMetricKey>(options: NnzStreamStatsOptions<K>): Promise<NnzStreamStats<K>>;"
        );
        sb.AppendLine(
            "  /** A drop-game theme pack by id: its manifest and the URL its art paths resolve against. An unknown id is the default pack. */"
        );
        sb.AppendLine("  dropPack(packId: string): Promise<NnzDropPack>;");
        sb.AppendLine(
            "  /** The text of one drop-pack file (an inline drawing) by the URL resolved against NnzDropPack.url. Only pack files load. */"
        );
        sb.AppendLine("  dropArt(url: string): Promise<string>;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzOverlaySpotify {");
        sb.AppendLine(
            "  /** A short-lived Spotify token for the Web Playback SDK. Never rejects: 'blocked' means the bot may not play"
        );
        sb.AppendLine(
            "   *  here (401/403), 'error' means the request failed. Ask again whenever the Spotify player wants a token. */"
        );
        sb.AppendLine(
            "  playbackToken(): Promise<{ token: string } | { error: 'blocked' | 'error' }>;"
        );
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzOverlayTemplate {");
        sb.AppendLine(
            "  /** Renders the template for this channel. Write helpers as {name:argument}; the names are in TemplateHelperName."
        );
        sb.AppendLine(
            "   *  values fill the plain names of the template. Rejects when the template is empty or over 4096 characters. */"
        );
        sb.AppendLine(
            "  render(template: string, values?: Record<string, string | number | boolean>): Promise<string>;"
        );
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzOverlayWidget {");
        sb.AppendLine("  /** The id of this widget. */");
        sb.AppendLine("  readonly id: string;");
        sb.AppendLine("  /** The name of this widget on the Overlays page. */");
        sb.AppendLine("  readonly name: string;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** Pipeline actions the widget runs as the channel owner, within the owner's own permissions. */"
        );
        sb.AppendLine("interface NnzOverlayActions {");
        sb.AppendLine(
            "  /** Runs one action (e.g. 'tts_synthesize', 'song_pause') with a pipeline step's parameters. Resolves with"
        );
        sb.AppendLine(
            "   *  the outcome, also when the bot refuses or the action fails; rejects only when the overlay is offline. */"
        );
        sb.AppendLine(
            "  invoke<T extends keyof NnzActionParams>(actionType: T, params: NnzActionParams[T], variables?: Record<string, string | number>): Promise<NnzActionResult>;"
        );
        sb.AppendLine(
            "  /** Same call for an action with no required field: params may be left out. */"
        );
        sb.AppendLine(
            "  invoke<T extends NnzActionsWithOptionalParams>(actionType: T, params?: NnzActionParams[T], variables?: Record<string, string | number>): Promise<NnzActionResult>;"
        );
        sb.AppendLine(
            "  /** Resolves true only for the first open copy of this widget to claim the key (e.g. a redemption id), for"
        );
        sb.AppendLine(
            "   *  ten minutes; false when another copy already claimed it. Claim an event before acting on it, so two OBS"
        );
        sb.AppendLine("   *  sources never both act.");
        sb.AppendLine(
            "   *  REJECTS (it never resolves false for these) when the overlay is not connected to the bot or the connection"
        );
        sb.AppendLine(
            "   *  drops mid-call, and when the bot refuses the claim: not authenticated, a widget that is not this channel's"
        );
        sb.AppendLine(
            "   *  (NOT_FOUND), or an empty key or one over 200 characters (VALIDATION_FAILED). Catch it, or an offline overlay"
        );
        sb.AppendLine("   *  surfaces as an unhandled rejection. */");
        sb.AppendLine("  claim(key: string): Promise<boolean>;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzActionResult {");
        sb.AppendLine("  success: boolean;");
        sb.AppendLine("  output: string | null;");
        sb.AppendLine("  error: string | null;");
        sb.AppendLine(
            "  /** Set when the bot refused to run it: AUTH_REQUIRED (the overlay connection is not signed in),"
        );
        sb.AppendLine(
            "   *  FORBIDDEN (another channel's widget, or this widget is turned off), NOT_FOUND, VALIDATION_FAILED or"
        );
        sb.AppendLine(
            "   *  RATE_LIMITED. A refusal is not exhaustive: treat an unknown code as a refusal too. */"
        );
        sb.AppendLine("  errorCode: string | null;");
        sb.AppendLine(
            "  /** The action's context after the run, e.g. tts.audioUrl and tts.durationMs. */"
        );
        sb.AppendLine("  variables: Record<string, string>;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("declare const NomNomz: NnzOverlaySdk;");
        sb.AppendLine();
        sb.AppendLine($"declare const WIDGET_SETTINGS: {settingsType};");
        sb.AppendLine("declare const WIDGET_EVENT_SUBSCRIPTIONS: string[];");
        sb.AppendLine();
        // A `declare const` is not a property of `window`, so `window.NomNomz` read as `any` without this.
        sb.AppendLine("interface Window {");
        sb.AppendLine("  NomNomz: NnzOverlaySdk;");
        sb.AppendLine($"  WIDGET_SETTINGS: {settingsType};");
        sb.AppendLine("  WIDGET_EVENT_SUBSCRIPTIONS: string[];");
        sb.Append('}');
        return sb.ToString();
    }

    // The shape defineSettings takes (the same fields settings.json uses) and the settings type read from it: each
    // declared key gets the value type its field type holds, so `settings.fontSize` is a number.
    private static void AppendSettingsDeclarationTypes(StringBuilder sb)
    {
        sb.AppendLine("/** One option of a select or multiselect field. */");
        sb.AppendLine("interface NnzSettingOption {");
        sb.AppendLine("  /** The value saved when this option is chosen. */");
        sb.AppendLine("  value: string;");
        sb.AppendLine("  /** The text the streamer sees. Defaults to the value. */");
        sb.AppendLine("  label?: string;");
        sb.AppendLine("}");
        sb.AppendLine();
        AppendSettingFieldTypes(sb);
        sb.AppendLine(
            "/** What nnz.defineSettings takes: the settings form of this widget or script. */"
        );
        sb.AppendLine("interface NnzSettingsDeclaration {");
        sb.AppendLine("  /** The fields of the form, in the order shown. */");
        sb.AppendLine("  fields: readonly NnzSettingField[];");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/** The value type one declared field holds. */");
        sb.AppendLine("type NnzSettingValue<F extends NnzSettingField> =");
        sb.AppendLine("  F extends { type: 'bool' } ? boolean");
        sb.AppendLine("  : F extends { type: 'number' } ? number");
        sb.AppendLine("  : F extends { type: 'text' | 'color' } ? string");
        sb.AppendLine(
            "  : F extends { type: 'select'; options: readonly { value: infer V }[] } ? V"
        );
        sb.AppendLine(
            "  : F extends { type: 'multiselect'; options: readonly { value: infer V }[] } ? V[]"
        );
        sb.AppendLine("  : F extends { type: 'list' } ? string[]");
        sb.AppendLine("  : NnzJsonValue;");
        sb.AppendLine();
        sb.AppendLine("/** The settings of a widget, typed from the form it declares. */");
        sb.AppendLine(
            "type NnzDeclaredSettings<D extends NnzSettingsDeclaration> = { [F in D['fields'][number] as F['key']]: NnzSettingValue<F> };"
        );
        sb.AppendLine();
    }

    // One interface per field type the settings parser accepts (CustomWidgetSettingsDeclaration), so a default of the
    // wrong type, a min on a text field or an unknown picker name is a compile error in the editor.
    private static void AppendSettingFieldTypes(StringBuilder sb)
    {
        sb.AppendLine("/** The keys every settings field shares. */");
        sb.AppendLine("interface NnzSettingFieldBase {");
        sb.AppendLine("  /** The name the script reads: settings.<key>. */");
        sb.AppendLine("  key: string;");
        sb.AppendLine("  /** The name the form shows. */");
        sb.AppendLine("  label?: string;");
        sb.AppendLine("  /** A short hint under the control. */");
        sb.AppendLine("  help?: string;");
        sb.AppendLine("  /** The section of the form this field sits in. */");
        sb.AppendLine("  group?: string;");
        sb.AppendLine("}");
        sb.AppendLine();

        string[] pickers = Enum.GetValues<PipelineActionFieldKind>()
            .Where(k => k.IsResourcePicker())
            .Select(k => $"'{k.ToWireName()}'")
            .ToArray();
        sb.AppendLine("/** A resource picker kind: the lookup list a text field shows. */");
        sb.AppendLine($"type NnzSettingPicker = {string.Join(" | ", pickers)};");
        sb.AppendLine();

        string[] choices =
        [
            "  /** The choices. At least one is required. */",
            "  options: readonly NnzSettingOption[];",
        ];
        AppendSettingFieldMember(sb, "Bool", "bool", "A true/false switch.", "boolean");
        AppendSettingFieldMember(
            sb,
            "Number",
            "number",
            "A number control.",
            "number",
            [
                "  /** The lowest number allowed. */",
                "  min?: number;",
                "  /** The highest number allowed. */",
                "  max?: number;",
                "  /** The step of the number control. */",
                "  step?: number;",
            ]
        );
        AppendSettingFieldMember(
            sb,
            "Text",
            "text",
            "A text box, or a resource lookup when a picker is set.",
            "string",
            [
                "  /** A resource picker kind; allowed on text fields only. */",
                "  picker?: NnzSettingPicker;",
            ]
        );
        AppendSettingFieldMember(sb, "Color", "color", "A color control.", "string");
        AppendSettingFieldMember(sb, "Json", "json", "A JSON text control.", "string");
        AppendSettingFieldMember(
            sb,
            "Select",
            "select",
            "A single choice; the default is the value of one option.",
            "string",
            choices
        );
        AppendSettingFieldMember(
            sb,
            "Multiselect",
            "multiselect",
            "A multiple choice; the default lists option values.",
            "readonly string[]",
            choices
        );
        AppendSettingFieldMember(sb, "List", "list", "A list of text items.", "readonly string[]");
        AppendSettingFieldMember(
            sb,
            "Group",
            "group",
            "A nested object of plain JSON values.",
            "Record<string, NnzJsonValue>"
        );

        sb.AppendLine(
            "/** One field of the settings form. Every field needs a key, a type and a default of that type. */"
        );
        sb.AppendLine("type NnzSettingField =");
        sb.AppendLine("  | NnzBoolSettingField");
        sb.AppendLine("  | NnzNumberSettingField");
        sb.AppendLine("  | NnzTextSettingField");
        sb.AppendLine("  | NnzColorSettingField");
        sb.AppendLine("  | NnzJsonSettingField");
        sb.AppendLine("  | NnzSelectSettingField");
        sb.AppendLine("  | NnzMultiselectSettingField");
        sb.AppendLine("  | NnzListSettingField");
        sb.AppendLine("  | NnzGroupSettingField;");
        sb.AppendLine();
    }

    private static void AppendSettingFieldMember(
        StringBuilder sb,
        string name,
        string type,
        string summary,
        string defaultType,
        string[]? extra = null
    )
    {
        sb.AppendLine($"/** {summary} */");
        sb.AppendLine($"interface Nnz{name}SettingField extends NnzSettingFieldBase {{");
        sb.AppendLine("  /** The kind of value, which decides the control the form shows. */");
        sb.AppendLine($"  type: '{type}';");
        sb.AppendLine("  /** The value used until the streamer saves another. */");
        sb.AppendLine($"  default: {defaultType};");
        foreach (string line in extra ?? [])
            sb.AppendLine(line);
        sb.AppendLine("}");
        sb.AppendLine();
    }

    // The drop-game theme pack (drop-game spec section 4): the manifest a pack.json holds, in stage pixels.
    private static void AppendDropPackTypes(StringBuilder sb)
    {
        sb.AppendLine("/** A width and height in the pack's stage pixels. */");
        sb.AppendLine("interface NnzDropPackSize { w: number; h: number; }");
        sb.AppendLine();
        sb.AppendLine("/** One picture of a pack; src is relative to the pack's own URL. */");
        sb.AppendLine("interface NnzDropPackSlot {");
        sb.AppendLine("  src: string;");
        sb.AppendLine("  anchor?: string;");
        sb.AppendLine("  size: NnzDropPackSize;");
        sb.AppendLine("  z?: number;");
        sb.AppendLine(
            "  /** Payload only: how many pixels the payload hangs up into the carrier. */"
        );
        sb.AppendLine("  tuck?: number;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** The landing band (src null: no band art). hitbox.y is where a payload stands; hitbox.w is the marker art's scoring width. */"
        );
        sb.AppendLine("interface NnzDropPackTarget extends Omit<NnzDropPackSlot, 'src'> {");
        sb.AppendLine("  src: string | null;");
        sb.AppendLine("  repeat?: 'x' | 'none';");
        sb.AppendLine("  hitbox: { y: number; w: number };");
        sb.AppendLine("  marker?: NnzDropPackSlot;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** What stays on the ground: a stage picture by score, scaled from minScale to maxScale over growMs. A null miss leaves the payload standing. */"
        );
        sb.AppendLine("interface NnzDropPackLanded {");
        sb.AppendLine("  anchor?: string;");
        sb.AppendLine("  size: NnzDropPackSize;");
        sb.AppendLine("  z?: number;");
        sb.AppendLine("  growWithScore?: { minScale: number; maxScale: number };");
        sb.AppendLine("  growMs?: number;");
        sb.AppendLine("  stages: { minScore: number; src: string }[];");
        sb.AppendLine("  miss?: { src: string } | null;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/** The pack.json of a drop-game theme pack. */");
        sb.AppendLine("interface NnzDropPackManifest {");
        sb.AppendLine("  id: string;");
        sb.AppendLine("  name: string;");
        sb.AppendLine("  version: string;");
        sb.AppendLine("  kind: string;");
        sb.AppendLine("  author: string;");
        sb.AppendLine("  license: string;");
        sb.AppendLine("  credits: string[];");
        sb.AppendLine("  stage: NnzDropPackSize;");
        sb.AppendLine(
            "  motion: { carrier: string; releaseAt?: number; sway?: number; windSensitivity?: number };"
        );
        sb.AppendLine("  slots: {");
        sb.AppendLine("    background: NnzDropPackSlot | null;");
        sb.AppendLine("    foreground: NnzDropPackSlot | null;");
        sb.AppendLine("    carrier: NnzDropPackSlot | null;");
        sb.AppendLine("    payload: NnzDropPackSlot;");
        sb.AppendLine("    target: NnzDropPackTarget;");
        sb.AppendLine("    landed: NnzDropPackLanded;");
        sb.AppendLine("  };");
        sb.AppendLine(
            "  effects?: { name: string; on: 'hit' | 'land' | 'miss'; src: string; size: NnzDropPackSize }[];"
        );
        sb.AppendLine("  sounds?: { spawn?: string; land?: string; hit?: string; miss?: string };");
        sb.AppendLine(
            "  labels?: { tag?: string; font?: string; colors?: { text?: string; background?: string } };"
        );
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** A loaded pack: the manifest and the URL its src paths resolve against. */"
        );
        sb.AppendLine("interface NnzDropPack {");
        sb.AppendLine("  url: string;");
        sb.AppendLine("  manifest: NnzDropPackManifest;");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    /// <summary>The one named type for caller JSON, so no SDK member needs <c>unknown</c> for it.</summary>
    public static string JsonValueTypes() =>
        "/** Any JSON value: what JSON.parse returns and JSON.stringify accepts. */\n"
        + "type NnzJsonValue = string | number | boolean | null | NnzJsonValue[] | { [key: string]: NnzJsonValue };\n"
        + "/** One value of a settings form that declares no schema: a text, number or switch, a list of texts, or a group of those. Not recursive, so Vue's reactive() can unwrap it. */\n"
        + "type NnzOpenSettingValue = string | number | boolean | null | string[] | { [key: string]: string | number | boolean | null | string[] };\n";

    // on / off / onAny. With the payload registry the handler gets the payload of the event it names; a name the
    // registry does not know (a variable event name, a frame the bot relays as is) stays usable but hands the
    // handler NnzJsonValue, never `any`.
    private static void AppendEventMethods(StringBuilder sb, string? customPayloadName)
    {
        const string Handler =
            "(data: NnzJsonValue, eventType: string, meta?: NnzEventMeta) => void";
        const string OnAnyDoc = "  /** Runs the handler for every event this widget receives. */";
        sb.AppendLine("  /** Runs the handler each time the event happens. */");
        if (customPayloadName is null)
        {
            sb.AppendLine($"  on(eventType: string, handler: {Handler}): NnzOverlaySdk;");
            sb.AppendLine(
                "  /** Removes a handler registered with on() — pass the SAME function reference. */"
            );
            sb.AppendLine($"  off(eventType: string, handler: {Handler}): NnzOverlaySdk;");
            sb.AppendLine(OnAnyDoc);
            sb.AppendLine(
                "  onAny(handler: (eventType: string, data: NnzJsonValue, meta?: NnzEventMeta) => void): NnzOverlaySdk;"
            );
            return;
        }

        const string TypedHandler =
            "(data: NnzWidgetEventMap[K], eventType: K, meta?: NnzEventMeta) => void";
        string customHandler =
            $"(data: {customPayloadName}, eventType: string, meta?: NnzEventMeta) => void";
        sb.AppendLine(
            $"  on<K extends keyof NnzWidgetEventMap>(eventType: K, handler: {TypedHandler}): NnzOverlaySdk;"
        );
        sb.AppendLine(
            $"  on(eventType: `custom.${{string}}`, handler: {customHandler}): NnzOverlaySdk;"
        );
        sb.AppendLine($"  on(eventType: string, handler: {Handler}): NnzOverlaySdk;");
        sb.AppendLine(
            "  /** Removes a handler registered with on() — pass the SAME function reference. */"
        );
        sb.AppendLine(
            $"  off<K extends keyof NnzWidgetEventMap>(eventType: K, handler: {TypedHandler}): NnzOverlaySdk;"
        );
        sb.AppendLine(
            $"  off(eventType: `custom.${{string}}`, handler: {customHandler}): NnzOverlaySdk;"
        );
        sb.AppendLine($"  off(eventType: string, handler: {Handler}): NnzOverlaySdk;");
        sb.AppendLine(OnAnyDoc);
        sb.AppendLine("  onAny(handler: (...event: NnzWidgetAnyEvent) => void): NnzOverlaySdk;");
    }

    private static void AppendVarKeyType(StringBuilder sb, IReadOnlyList<string> keys)
    {
        sb.AppendLine("/** The variable keys this script's trigger always sets. */");
        string union =
            keys.Count == 0
                ? "never"
                : string.Join(
                    " | ",
                    keys.Select(key =>
                        key.Contains("${", StringComparison.Ordinal)
                            ? $"`{key}`"
                            : $"'{key.Replace("'", "\\'")}'"
                    )
                );
        sb.AppendLine($"type NnzVarKey = {union};");
        sb.AppendLine();
    }

    private static void AppendBotFacade(StringBuilder sb, IReadOnlyList<string>? triggerKeys)
    {
        if (triggerKeys is not null)
            AppendVarKeyType(sb, triggerKeys);

        sb.AppendLine(
            "/** The primitive-in/primitive-out host facade every script runs against. */"
        );
        sb.AppendLine("declare const bot: {");
        sb.AppendLine("  /** The arguments the trigger passed in ('!roll 20' -> ['20']). */");
        sb.AppendLine("  args: string[];");
        if (triggerKeys is null)
        {
            sb.AppendLine(
                "  /** The value of a variable the pipeline set. null when the variable does not exist. */"
            );
            sb.AppendLine("  getVar(key: string): string | null;");
        }
        else
        {
            sb.AppendLine(
                "  /** The value of a variable this trigger always sets. A key the trigger does not set is flagged as a typo. */"
            );
            sb.AppendLine("  getVar(key: NnzVarKey): string | null;");
            sb.AppendLine(
                "  /** The value of a variable set by setVar or by an earlier pipeline step. Pass true to say the key is dynamic. null when it does not exist. */"
            );
            sb.AppendLine("  getVar(key: string, dynamic: true): string | null;");
        }
        sb.AppendLine(
            "  /** Sets a variable that later pipeline steps can read. The value is stored as text. */"
        );
        sb.AppendLine("  setVar(key: string, value: string): void;");
        sb.AppendLine("  /** Appends to the script's output (capped by the execution budget). */");
        sb.AppendLine("  send(message: string): void;");
        sb.AppendLine("  /** Stops the actions after this one in the same pipeline. */");
        sb.AppendLine("  stopPipeline(): void;");
        sb.AppendLine(
            "  /** The raw capability bridge every nnz.api.* wrapper goes through; an ungranted key is denied. */"
        );
        sb.AppendLine("  call(key: string, ...args: string[]): string | null;");
        sb.AppendLine("};");
        sb.AppendLine();
        sb.AppendLine(
            "/** Writes lines to the test run panel. Viewers never see them. Objects are shown as JSON. */"
        );
        sb.AppendLine("declare const console: {");
        sb.AppendLine("  /** Writes one line to the test run panel. */");
        sb.AppendLine("  log(...values: unknown[]): void;");
        sb.AppendLine("  /** Writes one line to the test run panel. Same as log. */");
        sb.AppendLine("  info(...values: unknown[]): void;");
        sb.AppendLine("  /** Marks the line with \"warn:\". */");
        sb.AppendLine("  warn(...values: unknown[]): void;");
        sb.AppendLine("  /** Marks the line with \"error:\". */");
        sb.AppendLine("  error(...values: unknown[]): void;");
        sb.AppendLine("};");
        sb.AppendLine();
        AppendTimers(sb);
        sb.AppendLine(SdkWebGlobalsTypings.Source);
    }

    // The standard timers the bootstrap installs. They run after the main code, inside the run's time budget.
    private static void AppendTimers(StringBuilder sb)
    {
        sb.AppendLine(
            "/** Calls handler once after the delay, with the extra arguments. Runs inside this run's time limit. Returns an id for clearTimeout. */"
        );
        sb.AppendLine(
            "declare function setTimeout<TArgs extends unknown[]>(handler: (...args: TArgs) => void | Promise<void>, delayMs?: number, ...args: TArgs): number;"
        );
        sb.AppendLine(
            "/** Calls handler every delayMs (at least 4 ms) until clearInterval. An interval left running ends the run at its time limit. */"
        );
        sb.AppendLine(
            "declare function setInterval<TArgs extends unknown[]>(handler: (...args: TArgs) => void | Promise<void>, delayMs?: number, ...args: TArgs): number;"
        );
        sb.AppendLine("/** Stops a timer from setTimeout before it runs. */");
        sb.AppendLine("declare function clearTimeout(id: number | undefined): void;");
        sb.AppendLine("/** Stops an interval from setInterval. */");
        sb.AppendLine("declare function clearInterval(id: number | undefined): void;");
        sb.AppendLine("/** Calls callback after the current code, before any timer. */");
        sb.AppendLine("declare function queueMicrotask(callback: () => void): void;");
    }

    // One named interface per nnz.<namespace> — hovering `nnz` itself now shows six short type references
    // instead of the whole batteries tree inline (owner: "a better type definition than it being a big
    // object"), and hovering e.g. `nnz.time` shows the named NnzTime signature directly.
    private static void AppendBatteryInterfaces(StringBuilder sb)
    {
        sb.AppendLine("interface NnzUnits {");
        sb.AppendLine(
            "  /** Converts a value between units, for example convert(10, 'km', 'mi'). Returns NaN when the units do not match. */"
        );
        sb.AppendLine("  convert(value: number, from: string, to: string): number;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzTime {");
        sb.AppendLine("  /** The current time as an ISO 8601 string. */");
        sb.AppendLine("  now(): string;");
        sb.AppendLine(
            "  /** Turns an ISO 8601 string into epoch ms. Returns NaN when the text is not a date. */"
        );
        sb.AppendLine("  parse(iso: string): number;");
        sb.AppendLine("  /** Turns epoch ms into an ISO 8601 string. */");
        sb.AppendLine("  format(epochMs: number): string;");
        sb.AppendLine(
            "  /** Adds ms to an ISO 8601 time and returns the new ISO 8601 time. Use a negative number to go back. */"
        );
        sb.AppendLine("  add(iso: string, ms: number): string;");
        sb.AppendLine(
            "  /** The difference a minus b, in ms. It is negative when a is earlier. */"
        );
        sb.AppendLine("  diff(a: string, b: string): number;");
        sb.AppendLine(
            "  /** Blocks up to 5000ms (clamped) before the script's NEXT statement runs — there is no "
        );
        sb.AppendLine(
            "   * event loop to resume a callback on, so this is a synchronous pause, not setTimeout. Counts "
        );
        sb.AppendLine(
            "   * against the run's own wall-clock budget. Typical use: nnz.time.sleep(nnz.api.tts.speak(line).durationMs) "
        );
        sb.AppendLine(
            "   * before nnz.api.chat.send(line), so the message lands once the line is actually spoken. */"
        );
        sb.AppendLine("  sleep(ms: number): void;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzMath {");
        sb.AppendLine("  /** Limits the value to the range min to max. */");
        sb.AppendLine("  clamp(value: number, min: number, max: number): number;");
        sb.AppendLine(
            "  /** Rounds the value to digits decimal places. digits is optional and defaults to 0. */"
        );
        sb.AppendLine("  round(value: number, digits?: number): number;");
        sb.AppendLine(
            "  /** The point between a and b at position t. t = 0 gives a and t = 1 gives b. */"
        );
        sb.AppendLine("  lerp(a: number, b: number, t: number): number;");
        sb.AppendLine("  /** The total of all values. */");
        sb.AppendLine("  sum(values: number[]): number;");
        sb.AppendLine("  /** The average of all values. 0 for an empty list. */");
        sb.AppendLine("  avg(values: number[]): number;");
        sb.AppendLine("  /** The smallest value. */");
        sb.AppendLine("  min(values: number[]): number;");
        sb.AppendLine("  /** The largest value. */");
        sb.AppendLine("  max(values: number[]): number;");
        sb.AppendLine(
            "  /** A random whole number from min to max, both included. The ends can be in either order. Returns NaN when there is no whole number between them, for example randomInt(1.2, 1.8). */"
        );
        sb.AppendLine("  randomInt(min: number, max: number): number;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzStr {");
        sb.AppendLine(
            "  /** Pads the start of the text up to length. pad is optional and defaults to a space. */"
        );
        sb.AppendLine("  padStart(value: string, length: number, pad?: string): string;");
        sb.AppendLine(
            "  /** Pads the end of the text up to length. pad is optional and defaults to a space. */"
        );
        sb.AppendLine("  padEnd(value: string, length: number, pad?: string): string;");
        sb.AppendLine("  /** Removes spaces from both ends of the text. */");
        sb.AppendLine("  trim(value: string): string;");
        sb.AppendLine("  /** The text in upper case. */");
        sb.AppendLine("  upper(value: string): string;");
        sb.AppendLine("  /** The text in lower case. */");
        sb.AppendLine("  lower(value: string): string;");
        sb.AppendLine("  /** The text with each word starting in upper case. */");
        sb.AppendLine("  title(value: string): string;");
        sb.AppendLine(
            "  /** Cuts the text to length characters, ellipsis included. ellipsis is optional and defaults to the ellipsis character. */"
        );
        sb.AppendLine("  truncate(value: string, length: number, ellipsis?: string): string;");
        sb.AppendLine(
            "  /** Turns the text into a lower case slug with dashes, for example 'Hello World' becomes 'hello-world'. */"
        );
        sb.AppendLine("  slugify(value: string): string;");
        sb.AppendLine(
            "  /** Fills each {name} in the template from values. A name with no value stays as it is. */"
        );
        sb.AppendLine("  format(template: string, values: Record<string, NnzJsonValue>): string;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzJson {");
        sb.AppendLine("  /** Parses JSON text. Returns null when the text is not valid JSON. */");
        sb.AppendLine("  parse(text: string): unknown;");
        sb.AppendLine(
            "  /** Turns a value into JSON text. Returns 'null' when the value cannot be serialized. */"
        );
        sb.AppendLine("  stringify(value: unknown): string;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzTemplate {");
        sb.AppendLine(
            "  /** Renders the template for this channel. Write helpers as {name:argument}; the names are in TemplateHelperName."
        );
        sb.AppendLine(
            "   *  values fill the plain names of the template. A template that is empty or over 4096 characters gives '' and sets lastError. */"
        );
        sb.AppendLine(
            "  render(template: string, values?: Record<string, string | number | boolean>): string;"
        );
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzRandom {");
        sb.AppendLine(
            "  /** A random whole number from min to max, both included. The ends can be in either order. Returns NaN when there is no whole number between them, for example int(1.2, 1.8). */"
        );
        sb.AppendLine("  int(min: number, max: number): number;");
        sb.AppendLine(
            "  /** A random item of the list. An empty list stops the script with an error. */"
        );
        sb.AppendLine("  pick<T>(items: readonly T[]): T;");
        sb.AppendLine("  /** A shuffled copy of the list. The original list stays as it is. */");
        sb.AppendLine("  shuffle<T>(items: readonly T[]): T[];");
        sb.AppendLine("  /** A random version 4 UUID. */");
        sb.AppendLine("  uuid(): string;");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    // One named interface per nnz.api.<namespace>, plus the NnzApi interface that groups them — same
    // readability goal as AppendBatteryInterfaces, one level deeper.
    private static void AppendApiInterfaces(StringBuilder sb)
    {
        sb.AppendLine("interface NnzApiUserNamespace {");
        sb.AppendLine(
            "  /** A viewer's public profile, found by id, login or internal id. id is optional and defaults to the user who triggered the script. null when no user matches. */"
        );
        sb.AppendLine("  get(id?: string): NnzApiUser | null;");
        sb.AppendLine(
            "  /** A Twitch account found by login, also when the user never chatted here. A leading @ and capital letters are fine. null when Twitch has no such login or the login is not valid. A run may ask Twitch 3 times; the 4th call returns null (see last.error). */"
        );
        sb.AppendLine("  lookup(login: string): NnzApiTwitchUser | null;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzApiEconomyNamespace {");
        sb.AppendLine(
            "  /** A viewer's balance in this channel's currency. userId is optional and defaults to the user who triggered the script. 0 when no viewer matches. */"
        );
        sb.AppendLine("  balance(userId?: string): number;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzApiChatNamespace {");
        sb.AppendLine("  /** Says a line in chat as the bot. */");
        sb.AppendLine("  send(text: string): void;");
        sb.AppendLine(
            "  /** Answers the chat message that started this script, as a threaded reply. If the platform"
        );
        sb.AppendLine(
            "   *  refuses the thread, it mentions the viewer instead. With no chat message, it says a normal line. */"
        );
        sb.AppendLine("  reply(text: string): void;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzApiMusicNamespace {");
        sb.AppendLine("  /** The track that plays now. null when nothing plays. */");
        sb.AppendLine("  nowPlaying(): NnzApiTrack | null;");
        sb.AppendLine(
            "  /** Requests a song by title, artist or link. Returns true when it was queued and false when it was refused. */"
        );
        sb.AppendLine("  queue(uri: string): boolean;");
        sb.AppendLine(
            "  /** Plays a track now and skips the song-request queue. Returns true when it plays and false when it was refused. */"
        );
        sb.AppendLine("  playNow(uri: string): boolean;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzApiHttpNamespace {");
        sb.AppendLine(
            "  /** Fetches an https URL and returns the response body as text. Returns null when the URL is not https, the request is blocked or the server does not answer with success. */"
        );
        sb.AppendLine("  fetch(url: string): string | null;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** Per-channel key/value state that persists between runs (64 KB per value, 200 keys). */"
        );
        sb.AppendLine("interface NnzApiStorageNamespace {");
        sb.AppendLine(
            "  /** The stored value for the key. null when nothing is stored under it. */"
        );
        sb.AppendLine("  get(key: string): string | null;");
        sb.AppendLine(
            "  /** Stores a text value under the key. Returns false when the write is refused, for example over the size limit. */"
        );
        sb.AppendLine("  set(key: string, value: string): boolean;");
        sb.AppendLine("  /** Deletes the key. Returns true when the call succeeded. */");
        sb.AppendLine("  delete(key: string): boolean;");
        sb.AppendLine(
            "  /** The stored keys. prefix is optional and keeps only keys that start with it. An empty list when none match. */"
        );
        sb.AppendLine("  list(prefix?: string): string[];");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** Speak text on the overlay; read/assign a viewer's per-channel voice (setVoice with no voiceId clears to the channel default). */"
        );
        sb.AppendLine("interface NnzApiTtsNamespace {");
        sb.AppendLine(
            "  /** Leave voiceId, ratePercent or pitchPercent undefined to keep the normal value. The line speaks in the bot's own voice unless asUser is set: 'viewer' reads it in the triggering viewer's saved voice, a login or id in that user's saved voice. Null when TTS refused the line or asUser is unknown. */"
        );
        sb.AppendLine(
            "  speak(text: string, voiceId?: string, ratePercent?: number, pitchPercent?: number, asUser?: string): NnzApiTtsResult | null;"
        );
        sb.AppendLine(
            "  /** Speaks 1 to 20 parts, each in its own voice, as ONE audio clip. Null when a part is invalid or TTS refused the line. */"
        );
        sb.AppendLine(
            "  speakSequence(segments: (NnzApiTtsSegment | NnzApiTtsPause)[]): NnzApiTtsResult | null;"
        );
        sb.AppendLine(
            "  /** The voice assigned to a viewer. userIdOrLogin is optional and defaults to the user who triggered the script. null when the viewer uses the channel default or no viewer matches. */"
        );
        sb.AppendLine("  getVoice(userIdOrLogin?: string): NnzApiTtsVoice | null;");
        sb.AppendLine(
            "  /** Assigns a voice to a viewer. voiceId is optional: leave it out to clear back to the channel default. Returns false when it fails. */"
        );
        sb.AppendLine("  setVoice(userIdOrLogin: string, voiceId?: string): boolean;");
        sb.AppendLine(
            "  /** The voices of the catalogue, at most 100. provider is optional, for example Edge. locale is optional: en-US gives that locale, en gives every English locale. An empty array when the catalogue fails. */"
        );
        sb.AppendLine("  listVoices(provider?: string, locale?: string): NnzApiTtsVoiceOption[];");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** A viewer's channel stats (messages/watchtime/first-seen/redemptions/song requests/commands used); the triggering user when no arg. */"
        );
        sb.AppendLine("interface NnzApiStatsNamespace {");
        sb.AppendLine(
            "  /** A viewer's channel stats. userIdOrLogin is optional and defaults to the user who triggered the script. A viewer never seen gets zeros. */"
        );
        sb.AppendLine("  viewer(userIdOrLogin?: string): NnzApiViewerStats;");
        sb.AppendLine(
            "  /** Any metrics of one stream, by key. null on an unknown key or when the channel has no such stream. */"
        );
        sb.AppendLine(
            "  stream<K extends NnzStreamMetricKey>(options: NnzStreamStatsOptions<K>): NnzStreamStats<K> | null;"
        );
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** Push an event to one of this channel's enabled widgets (by id or name). */"
        );
        sb.AppendLine("interface NnzApiWidgetNamespace {");
        sb.AppendLine(
            "  /** Sends an event to a widget. data is optional. Returns false when no widget matches, the widget is turned off, no browser source has it open, or the send fails. */"
        );
        sb.AppendLine(
            "  emit(widgetIdOrName: string, eventType: string, data?: NnzJsonValue): boolean;"
        );
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** Read / patch a channel-point reward (by id or title); update needs a bot-manageable reward. */"
        );
        sb.AppendLine("interface NnzApiRewardNamespace {");
        sb.AppendLine(
            "  /** A channel-point reward, found by id or title. null when no reward matches. */"
        );
        sb.AppendLine("  get(rewardIdOrTitle: string): NnzApiReward | null;");
        sb.AppendLine(
            "  /** Applies the patch to a reward. Returns false when no reward matches, the bot cannot manage it or the update fails. */"
        );
        sb.AppendLine("  update(rewardIdOrTitle: string, patch: NnzApiRewardPatch): boolean;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** Schedule a saved pipeline to run once after a delay in seconds, rounded up to whole seconds (survives restarts); optional variables + dedupeKey (re-scheduling with the same key replaces the pending run). */"
        );
        sb.AppendLine("interface NnzApiScheduleNamespace {");
        sb.AppendLine(
            "  /** Runs a saved pipeline once after the delay. variables and dedupeKey are optional. Returns false when the pipeline is not found or the schedule is refused. */"
        );
        sb.AppendLine(
            "  pipeline(pipelineName: string, delaySeconds: number, variables?: Record<string, string>, dedupeKey?: string): boolean;"
        );
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("/** A failed host call, as nnz.lastError returns it. */");
        sb.AppendLine("interface NnzApiError {");
        sb.AppendLine("  /** Why the call failed. */");
        sb.AppendLine(
            "  code: 'invalid_argument' | 'not_found' | 'refused' | 'rate_limited' | 'limit_exceeded' | 'upstream_failed';"
        );
        sb.AppendLine("  /** A human-readable reason. */");
        sb.AppendLine("  message: string;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine(
            "/** What nnz.api.actions.invoke returns for one run of a pipeline action. */"
        );
        sb.AppendLine("interface NnzApiActionResult {");
        sb.AppendLine("  /** True when the action ran to completion. */");
        sb.AppendLine("  success: boolean;");
        sb.AppendLine("  /** The action's text output. null when it produced none. */");
        sb.AppendLine("  output: string | null;");
        sb.AppendLine("  /** Why the action failed. null when it succeeded. */");
        sb.AppendLine("  error: string | null;");
        sb.AppendLine("  /** The variables the action set, by name. */");
        sb.AppendLine("  variables: Record<string, string>;");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzApiActionsNamespace {");
        sb.AppendLine(
            "  /** Runs one pipeline action by its type, for example 'tts_synthesize'. The type must be a string literal: the grant is per type. */"
        );
        sb.AppendLine(
            "  invoke<T extends keyof NnzActionParams>(actionType: T, params: NnzActionParams[T], variables?: Record<string, string | number>): NnzApiActionResult;"
        );
        sb.AppendLine(
            "  /** Same call for an action with no required field: params may be left out. */"
        );
        sb.AppendLine(
            "  invoke<T extends NnzActionsWithOptionalParams>(actionType: T, params?: NnzActionParams[T], variables?: Record<string, string | number>): NnzApiActionResult;"
        );
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("interface NnzApi {");
        sb.AppendLine("  /** Runs a pipeline action by its type. */");
        sb.AppendLine("  actions: NnzApiActionsNamespace;");
        sb.AppendLine("  /** Read a viewer's public profile. */");
        sb.AppendLine("  user: NnzApiUserNamespace;");
        sb.AppendLine("  /** Read a viewer's currency balance. */");
        sb.AppendLine("  economy: NnzApiEconomyNamespace;");
        sb.AppendLine("  /** Send chat messages as the bot. */");
        sb.AppendLine("  chat: NnzApiChatNamespace;");
        sb.AppendLine("  /** Read the playing track and request songs. */");
        sb.AppendLine("  music: NnzApiMusicNamespace;");
        sb.AppendLine("  /** Fetch an https URL. */");
        sb.AppendLine("  http: NnzApiHttpNamespace;");
        sb.AppendLine("  /** Per-channel storage that persists between runs. */");
        sb.AppendLine("  storage: NnzApiStorageNamespace;");
        sb.AppendLine("  /** Speak text on the overlay and manage viewer voices. */");
        sb.AppendLine("  tts: NnzApiTtsNamespace;");
        sb.AppendLine("  /** Read a viewer's channel stats. */");
        sb.AppendLine("  stats: NnzApiStatsNamespace;");
        sb.AppendLine("  /** Send events to this channel's widgets. */");
        sb.AppendLine("  widget: NnzApiWidgetNamespace;");
        sb.AppendLine("  /** Read and update channel-point rewards. */");
        sb.AppendLine("  reward: NnzApiRewardNamespace;");
        sb.AppendLine("  /** Run a saved pipeline later. */");
        sb.AppendLine("  schedule: NnzApiScheduleNamespace;");
        sb.AppendLine("}");
        sb.AppendLine();
    }
}

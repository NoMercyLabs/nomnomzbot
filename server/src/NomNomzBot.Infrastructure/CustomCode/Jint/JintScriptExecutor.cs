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

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Jint;
using Jint.Native;
using Jint.Runtime;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.CustomCode.Enums;

namespace NomNomzBot.Infrastructure.CustomCode.Jint;

/// <summary>
/// The self-host sandbox executor (custom-code.md §3.1, code-execution-sandbox.md §4.2). Runs compiled JS in a
/// fresh hardened Jint engine under the resource budget; the only guest surface is a primitive-in/primitive-out
/// <c>bot</c> facade whose side-effecting calls reach host code ONLY through the per-execution
/// <see cref="IScriptHostBridge"/>, capability-key-gated and host-call-budgeted. NEVER throws a sandbox escape
/// outward — every fault maps to the matching <see cref="ScriptExecutionOutcome"/> (fail-closed).
/// </summary>
public sealed partial class JintScriptExecutor : IScriptExecutor
{
    private readonly ILogger<JintScriptExecutor> _logger;

    public JintScriptExecutor()
        : this(NullLogger<JintScriptExecutor>.Instance) { }

    public JintScriptExecutor(ILogger<JintScriptExecutor> logger)
    {
        _logger = logger;
    }

    public ScriptRuntimeKind Runtime => ScriptRuntimeKind.Jint;

    // The ceiling on a single NomNomz.time.sleep(ms) call — comfortably covers the going use case (holding a
    // chat.send for TTS's own reported durationMs, typically 1-3s) without letting one call alone claim the
    // whole self-host baseline wall-clock budget (ScriptContracts.WallClockMs: 8000).
    private const double MaxSleepMs = 5000;

    // Builds the `bot` facade and the batteries-included `NomNomz` SDK (dev-platform.md §3.1) from the host
    // primitives. Host-driven Execute (not guest eval), so it is allowed under DisableStringCompilation:
    // JSON.parse, Date, and regex literals are safe builtins (not code-from-string). The `NomNomz` global carries
    // pure-JS batteries (no host call, no budget cost — NomNomz.units/time/math/str/json/random) and the typed
    // `NomNomz.api.*` wrappers, each a thin call over the SAME `bot.call(key, …)` capability bridge (so an ungranted
    // key still denies at run time, unchanged). `bot` stays as-is so existing scripts and the executor tests keep
    // working.
    // internal (not private): SdkScriptSurfaceDriftTests executes THIS string in a real hardened engine and
    // enumerates the globals it creates, so the generated nnz.d.ts can never again declare a member the sandbox
    // does not have (or miss one it does). InternalsVisibleTo(NomNomzBot.Infrastructure.Tests) is already wired.
    /// <summary>How many <c>console.*</c> lines one run keeps; the rest are counted, not stored.</summary>
    internal const int MaxLogLines = 200;

    internal const string Bootstrap =
        ScriptWebGlobals.Source
        + """

            var console = (function () {
                function text(value) {
                    if (typeof value === 'string') { return value; }
                    if (value === undefined) { return 'undefined'; }
                    try { var json = JSON.stringify(value); return json === undefined ? String(value) : json; }
                    catch (e) { return String(value); }
                }
                function line(level) {
                    return function () {
                        __log(level, Array.prototype.slice.call(arguments).map(text).join(' '));
                    };
                }
                return { log: line(''), info: line(''), warn: line('warn'), error: line('error') };
            })();
            // The standard timers. Callbacks run after the main code, in time order, inside the run's own time budget.
            var setTimeout, setInterval, clearTimeout, clearInterval, queueMicrotask;
            (function () {
                function schedule(name, repeats) {
                    return function (handler, ms) {
                        if (typeof handler !== 'function') { throw new TypeError(name + ' needs a function to call'); }
                        return __timerAdd(handler, Number(ms) || 0, repeats, Array.prototype.slice.call(arguments, 2));
                    };
                }
                function clear(id) { if (typeof id === 'number') { __timerClear(id); } }
                setTimeout = schedule('setTimeout', false);
                setInterval = schedule('setInterval', true);
                clearTimeout = clear;
                clearInterval = clear;
                queueMicrotask = function (callback) {
                    if (typeof callback !== 'function') { throw new TypeError('queueMicrotask needs a function to call'); }
                    Promise.resolve().then(callback);
                };
            })();
            var bot, NomNomz;
            (function () {
            // A left-out argument is never turned into the text "undefined" or "null": a required one is a
            // script error that names the call and the argument; an optional one is skipped by the caller.
            function missing(v) { return v === undefined || v === null; }
            // Own-key lookup: a name every object inherits (constructor, __proto__, ...) is never a table entry.
            function own(table, name) { return Object.prototype.hasOwnProperty.call(table, name); }
            function need(call, what, v) {
                if (missing(v)) { throw new Error(call + ' needs ' + what); }
                return String(v);
            }
            bot = {
                args: JSON.parse(__argsJson),
                getVar: function (k) { return __getVar(need('bot.getVar', 'a key', k)); },
                setVar: function (k, v) { __setVar(need('bot.setVar', 'a key', k), need('bot.setVar', 'a value', v)); },
                send: function (m) { __send(need('bot.send', 'a message', m)); },
                stopPipeline: function () { __stop(); },
                call: function (k) {
                    var key = need('bot.call', 'a key', k);
                    var rest = Array.prototype.slice.call(arguments, 1);
                    for (var i = 0; i < rest.length; i++) {
                        if (missing(rest[i])) { throw new Error('bot.call needs a value for argument ' + (i + 1)); }
                    }
                    return __call(key, JSON.stringify(rest.map(String)));
                }
            };
            // The settings the streamer chose in the generated form, over the declared defaults. Frozen: a script reads
            // them and never changes them (a change would only last one run and would hide a real settings mistake).
            var settings = Object.freeze(JSON.parse(__settingsJson));
            // The calls a settings form is written with. The bot reads them from the source, so here they only have to
            // exist. No var: a script may still name its own variable field.
            function declared() { return null; }
            globalThis.field = {
                toggle: declared, number: declared, text: declared, color: declared, list: declared,
                time: declared, date: declared, dateTime: declared, timeZone: declared, duration: declared,
                group: declared, json: declared, select: declared, multiselect: declared, pick: declared
            };
            NomNomz = {
                settings: settings,
                // The call that declares the settings form. The bot reads the object literal when it saves the script; at
                // run time it only hands back the same frozen settings, so declaring and reading stay one statement.
                defineSettings: function (form) { return settings; },
                get lastError() { var r = __call('last.error', '[]'); return r ? JSON.parse(r) : null; },
                units: {
                    convert: function (value, from, to) {
                        var v = Number(value);
                        var f = String(from).toLowerCase();
                        var t = String(to).toLowerCase();
                        var temp = { c: 1, celsius: 1, f: 1, fahrenheit: 1, k: 1, kelvin: 1 };
                        if (own(temp, f) && own(temp, t)) {
                            var celsius;
                            if (f === 'c' || f === 'celsius') { celsius = v; }
                            else if (f === 'f' || f === 'fahrenheit') { celsius = (v - 32) * 5 / 9; }
                            else { celsius = v - 273.15; }
                            if (t === 'c' || t === 'celsius') { return celsius; }
                            if (t === 'f' || t === 'fahrenheit') { return celsius * 9 / 5 + 32; }
                            return celsius + 273.15;
                        }
                        var dims = [
                            { mm: 0.001, cm: 0.01, m: 1, km: 1000, "in": 0.0254, inch: 0.0254, ft: 0.3048, foot: 0.3048, yd: 0.9144, yard: 0.9144, mi: 1609.344, mile: 1609.344 },
                            { mg: 0.001, g: 1, kg: 1000, oz: 28.349523125, lb: 453.59237, ton: 1000000 },
                            { ms: 0.001, s: 1, sec: 1, min: 60, h: 3600, hr: 3600, hour: 3600, day: 86400, week: 604800 }
                        ];
                        for (var i = 0; i < dims.length; i++) {
                            if (own(dims[i], f) && own(dims[i], t)) {
                                return v * dims[i][f] / dims[i][t];
                            }
                        }
                        return NaN;
                    }
                },
                time: {
                    now: function () { return new Date().toISOString(); },
                    parse: function (iso) { return Date.parse(String(iso)); },
                    format: function (epochMs) { return new Date(Number(epochMs)).toISOString(); },
                    add: function (iso, ms) { return new Date(Date.parse(String(iso)) + Number(ms)).toISOString(); },
                    diff: function (a, b) { return Date.parse(String(a)) - Date.parse(String(b)); },
                    // A bounded, synchronous pause — NOT a callback-based setTimeout: Jint runs the script to
                    // completion in one call with no event loop to invoke a callback afterward, so a script simply
                    // holds here (consuming its own wall-clock budget, request.Budget.WallClockMs — no separate
                    // timer, no extra thread) before its NEXT statement runs. Clamped host-side (__sleep) so one
                    // call can never claim the whole budget. The going example: NomNomz.api.tts.speak(line) returns
                    // { durationMs }, and NomNomz.time.sleep(result.durationMs) holds chat.send until the line is
                    // actually spoken.
                    sleep: function (ms) { need('NomNomz.time.sleep', 'a number of milliseconds', ms); var n = Number(ms); if (n !== n) { throw new Error('NomNomz.time.sleep needs a number of milliseconds'); } __sleep(n); }
                },
                math: {
                    clamp: function (value, min, max) { value = Number(value); min = Number(min); max = Number(max); return value < min ? min : (value > max ? max : value); },
                    round: function (value, digits) { var d = Math.pow(10, Number(digits) || 0); return Math.round(Number(value) * d) / d; },
                    lerp: function (a, b, t) { return Number(a) + (Number(b) - Number(a)) * Number(t); },
                    sum: function (values) { var s = 0; for (var i = 0; i < values.length; i++) { s += Number(values[i]); } return s; },
                    avg: function (values) { return values.length ? NomNomz.math.sum(values) / values.length : 0; },
                    min: function (values) { return Math.min.apply(null, values.map(Number)); },
                    max: function (values) { return Math.max.apply(null, values.map(Number)); },
                    randomInt: function (min, max) { var a = Number(min), b = Number(max); var lo = Math.ceil(Math.min(a, b)); var hi = Math.floor(Math.max(a, b)); if (lo > hi) { return NaN; } return Math.floor(Math.random() * (hi - lo + 1)) + lo; }
                },
                str: {
                    padStart: function (value, length, pad) { return String(value).padStart(Number(length), pad === undefined || pad === null ? ' ' : String(pad)); },
                    padEnd: function (value, length, pad) { return String(value).padEnd(Number(length), pad === undefined || pad === null ? ' ' : String(pad)); },
                    trim: function (value) { return String(value).trim(); },
                    upper: function (value) { return String(value).toUpperCase(); },
                    lower: function (value) { return String(value).toLowerCase(); },
                    title: function (value) { return String(value).replace(/\w\S*/g, function (w) { return w.charAt(0).toUpperCase() + w.substr(1).toLowerCase(); }); },
                    truncate: function (value, length, ellipsis) { value = String(value); ellipsis = ellipsis === undefined || ellipsis === null ? '…' : String(ellipsis); length = Number(length); return value.length <= length ? value : value.slice(0, Math.max(0, length - ellipsis.length)) + ellipsis; },
                    slugify: function (value) { return String(value).toLowerCase().trim().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, ''); },
                    format: function (template, values) { return String(template).replace(/\{(\w+)\}/g, function (m, k) { return values && own(values, k) && values[k] !== undefined ? String(values[k]) : m; }); }
                },
                json: {
                    parse: function (text) { try { return JSON.parse(String(text)); } catch (e) { return null; } },
                    // JSON.stringify returns undefined (no throw) for undefined, a function, a symbol, or a toJSON that
                    // yields one; the declared type is string, so those become 'null' like a throwing value does.
                    stringify: function (value) { try { var s = JSON.stringify(value); return typeof s === 'string' ? s : 'null'; } catch (e) { return 'null'; } }
                },
                random: {
                    int: function (min, max) { return NomNomz.math.randomInt(min, max); },
                    pick: function (items) { if (missing(items) || !(items.length > 0)) { throw new Error('NomNomz.random.pick needs a list with at least one item'); } return items[Math.floor(Math.random() * items.length)]; },
                    shuffle: function (items) { var a = items.slice(); for (var i = a.length - 1; i > 0; i--) { var j = Math.floor(Math.random() * (i + 1)); var tmp = a[i]; a[i] = a[j]; a[j] = tmp; } return a; },
                    uuid: function () { return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, function (c) { var r = Math.random() * 16 | 0; var val = c === 'x' ? r : (r & 0x3 | 0x8); return val.toString(16); }); }
                },
                template: {
                    render: function (template, values) { return bot.call('template.render', need('NomNomz.template.render', 'a template', template), missing(values) ? '{}' : JSON.stringify(values)); }
                },
                api: {
                    actions: {
                        invoke: function (actionType, params, variables) {
                            var args = ['actions.invoke:' + need('actions.invoke', 'an action type', actionType)];
                            var hasVariables = variables !== undefined && variables !== null;
                            if (hasVariables || (params !== undefined && params !== null))
                                args.push(params === undefined || params === null ? '' : JSON.stringify(params));
                            if (hasVariables) args.push(JSON.stringify(variables));
                            return JSON.parse(bot.call.apply(bot, args));
                        }
                    },
                    chat: {
                        send: function (text) { bot.call('chat.send', need('chat.send', 'a message', text)); },
                        reply: function (text) { bot.call('chat.reply', need('chat.reply', 'a message', text)); }
                    },
                    user: {
                        get: function (id) { var r = id === undefined || id === null ? bot.call('user.get') : bot.call('user.get', String(id)); return r ? JSON.parse(r) : null; },
                        lookup: function (login) { var r = bot.call('user.lookup', need('user.lookup', 'a twitch login', login)); return r ? JSON.parse(r) : null; }
                    },
                    economy: {
                        balance: function (userId) { var r = userId === undefined || userId === null ? bot.call('economy.read') : bot.call('economy.read', String(userId)); return Number(r); }
                    },
                    music: {
                        queue: function (uri) { return bot.call('music.queue', need('music.queue', 'a track uri', uri)) === 'true'; },
                        playNow: function (uri) { return NomNomz.api.actions.invoke('play_track_once', { track_uri: need('music.playNow', 'a track uri', uri) }).success === true; },
                        nowPlaying: function () { var r = bot.call('music.nowPlaying'); return r ? JSON.parse(r) : null; }
                    },
                    http: {
                        fetch: function (url) { return bot.call('http.fetch', need('http.fetch', 'a url', url)); }
                    },
                    storage: {
                        get: function (key) { return bot.call('storage.get', need('storage.get', 'a key', key)); },
                        set: function (key, value) { return bot.call('storage.set', need('storage.set', 'a key', key), need('storage.set', 'a value', value)) === 'ok'; },
                        delete: function (key) { return bot.call('storage.delete', need('storage.delete', 'a key', key)) === 'ok'; },
                        list: function (prefix) { var r = prefix === undefined || prefix === null ? bot.call('storage.list') : bot.call('storage.list', String(prefix)); return r ? JSON.parse(r) : []; }
                    },
                    tts: {
                        // ratePercent/pitchPercent are optional per-call SSML prosody overrides (e.g. an "evil
                        // wizard" voice for one line) -- never persisted against the channel's TTS config. An
                        // undefined or null param is "no override" (''), never the literal "undefined"; trailing
                        // ones are dropped so a 1-arg call still sends one arg.
                        speak: function (text, voiceId, ratePercent, pitchPercent, asUser) {
                            var args = ['tts.speak', need('tts.speak', 'the text to say', text)];
                            var rest = [voiceId, ratePercent, pitchPercent, asUser];
                            while (rest.length && (rest[rest.length - 1] === undefined || rest[rest.length - 1] === null)) rest.pop();
                            for (var i = 0; i < rest.length; i++) args.push(rest[i] === undefined || rest[i] === null ? '' : String(rest[i]));
                            var r = bot.call.apply(bot, args);
                            return r ? JSON.parse(r) : null;
                        },
                        // One call, up to 20 { text, voice?, rate?, pitch?, breakAfterMs? } parts, played as ONE audio
                        // clip. The host validates the shape; a non-array is sent as-is so it fails there, not here.
                        speakSequence: function (segments) {
                            var r = bot.call('tts.speakSequence', JSON.stringify(segments === undefined ? null : segments));
                            return r ? JSON.parse(r) : null;
                        },
                        getVoice: function (userIdOrLogin) { var r = missing(userIdOrLogin) ? bot.call('tts.voice.get') : bot.call('tts.voice.get', String(userIdOrLogin)); return r ? JSON.parse(r) : null; },
                        setVoice: function (userIdOrLogin, voiceId) { return bot.call('tts.voice.set', need('tts.setVoice', 'a user id or login', userIdOrLogin), missing(voiceId) ? '' : String(voiceId)) === 'ok'; },
                        listVoices: function (provider, locale) {
                            var args = ['tts.voice.list'];
                            if (!missing(provider) || !missing(locale)) args.push(missing(provider) ? '' : String(provider));
                            if (!missing(locale)) args.push(String(locale));
                            var r = bot.call.apply(bot, args);
                            return r ? JSON.parse(r) : [];
                        }
                    },
                    stats: {
                        viewer: function (userIdOrLogin) { var r = userIdOrLogin === undefined || userIdOrLogin === null ? bot.call('stats.viewer') : bot.call('stats.viewer', String(userIdOrLogin)); return r ? JSON.parse(r) : null; },
                        stream: function (options) { var o = options || {}; var keys = (o.metrics || []).join(','); var r = missing(o.stream) ? bot.call('stats.stream', keys) : bot.call('stats.stream', keys, String(o.stream)); return r ? JSON.parse(r) : null; }
                    },
                    widget: {
                        emit: function (widgetIdOrName, eventType, data) {
                            var widget = need('widget.emit', 'a widget id or name', widgetIdOrName);
                            var type = need('widget.emit', 'an event type', eventType);
                            var r = missing(data) ? bot.call('widget.emit', widget, type) : bot.call('widget.emit', widget, type, JSON.stringify(data));
                            return r === 'ok';
                        }
                    },
                    reward: {
                        get: function (rewardIdOrTitle) { var r = bot.call('reward.get', need('reward.get', 'a reward id or title', rewardIdOrTitle)); return r ? JSON.parse(r) : null; },
                        update: function (rewardIdOrTitle, patch) {
                            var reward = need('reward.update', 'a reward id or title', rewardIdOrTitle);
                            if (missing(patch)) { throw new Error('reward.update needs a patch'); }
                            return bot.call('reward.update', reward, JSON.stringify(patch)) === 'ok';
                        }
                    },
                    schedule: {
                        pipeline: function (pipelineName, delaySeconds, variables, dedupeKey) {
                            // The host schedules whole seconds; rounding up never fires a pipeline early.
                            var name = need('schedule.pipeline', 'a pipeline name', pipelineName);
                            var d = String(Math.ceil(Number(need('schedule.pipeline', 'a delay in seconds', delaySeconds))));
                            var v = missing(variables) ? '{}' : JSON.stringify(variables);
                            return (missing(dedupeKey)
                                ? bot.call('schedule.pipeline', name, d, v)
                                : bot.call('schedule.pipeline', name, d, v, String(dedupeKey))) === 'ok';
                        }
                    }
                }
            };
            })();
            """;

    public Task<Result<ScriptCompilation>> CompileAsync(
        string sourceCode,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            // Parse only — never execute (no side effects, no host imports) — to reject syntax errors at save time.
            Engine.PrepareScript(sourceCode);
        }
        catch (Exception ex)
        {
            return Task.FromResult(
                Result.Failure<ScriptCompilation>(
                    $"Script failed to compile: {ex.Message}",
                    "VALIDATION_FAILED",
                    errorData: (
                        ex as Acornima.ParseErrorException
                        ?? ex.InnerException as Acornima.ParseErrorException
                    ) switch
                    {
                        { } parse => ToSourcePosition(
                            sourceCode,
                            parse.LineNumber,
                            parse.Column + 1
                        ),
                        _ => null,
                    }
                )
            );
        }

        if (HasNonLiteralActionType(sourceCode))
            return Task.FromResult(
                Result.Failure<ScriptCompilation>(
                    "NomNomz.api.actions.invoke needs its action type as a string literal (for example 'tts_synthesize'): a grant is per action type, so a computed type can never be granted.",
                    "VALIDATION_FAILED"
                )
            );

        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sourceCode)));
        return Task.FromResult(
            Result.Success(
                new ScriptCompilation(sourceCode, hash, DeclaredCapabilities(sourceCode))
            )
        );
    }

    // Heuristic save-time capability declaration: every `bot.call("key", …)` host import the script makes.
    // The broker then validates each against the catalogue + gates; an undeclared call is denied at run time.
    [GeneratedRegex("""bot\.call\(\s*["']([a-zA-Z][a-zA-Z0-9.]*)["']""")]
    private static partial Regex HostCallPattern();

    // The ergonomic `NomNomz.api.<group>.<method>(…)` wrappers (dev-platform.md §3.1) resolve to the SAME broker
    // catalogue keys as `bot.call`, so a script that only ever reaches for `NomNomz.api.*` still declares (and thus
    // is granted / denied on) the right capabilities. Captures `<group>.<method>`; the map below is the 1:1
    // wrapper→key correspondence baked into the bootstrap.
    [GeneratedRegex("""NomNomz\.api\.([a-zA-Z]+)\.([a-zA-Z]+)""")]
    private static partial Regex ApiCallPattern();

    // `NomNomz.template.render(...)` sits beside the batteries, not under NomNomz.api, but it is one host call, so the
    // save-time scan declares its capability the same way.
    [GeneratedRegex("""NomNomz\.template\.render\b""")]
    private static partial Regex TemplateRenderPattern();

    // `NomNomz.api.actions.invoke('<type>', ...)` is granted per action type (`actions.invoke:<type>`), so the type
    // must be a string literal the save-time scan can read. Group 2 is the literal type; absent means computed.
    [GeneratedRegex(
        """NomNomz\.api\.actions\.invoke\s*\(\s*(?:(["'])([A-Za-z][A-Za-z0-9_.-]*)\1\s*[,)])?"""
    )]
    private static partial Regex ActionInvokePattern();

    // The standard `fetch(...)` (bare or `globalThis.fetch(...)`) goes out through the http.fetch grant, so the scan
    // declares it like `NomNomz.api.http.fetch`. A method named fetch on another object is not the global.
    [GeneratedRegex("""(?<![\w$.])(?:globalThis\.)?fetch\s*\(""")]
    private static partial Regex GlobalFetchPattern();

    private static bool HasNonLiteralActionType(string sourceCode) =>
        ActionInvokePattern().Matches(sourceCode).Any(m => !m.Groups[2].Success);

    private static readonly Dictionary<string, string> ApiMethodCapabilities = new(
        StringComparer.Ordinal
    )
    {
        ["chat.send"] = "chat.send",
        ["chat.reply"] = "chat.reply",
        ["user.get"] = "user.get",
        ["user.lookup"] = "user.lookup",
        ["economy.balance"] = "economy.read",
        ["music.queue"] = "music.queue",
        ["music.playNow"] = "actions.invoke:play_track_once",
        ["music.nowPlaying"] = "music.nowPlaying",
        ["http.fetch"] = "http.fetch",
        ["storage.get"] = "storage.get",
        ["storage.set"] = "storage.set",
        ["storage.delete"] = "storage.delete",
        ["storage.list"] = "storage.list",
        ["tts.speak"] = "tts.speak",
        ["tts.speakSequence"] = "tts.speakSequence",
        ["tts.getVoice"] = "tts.voice.get",
        ["tts.setVoice"] = "tts.voice.set",
        ["tts.listVoices"] = "tts.voice.list",
        ["stats.viewer"] = "stats.viewer",
        ["stats.stream"] = "stats.stream",
        ["widget.emit"] = "widget.emit",
        ["reward.get"] = "reward.get",
        ["reward.update"] = "reward.update",
        ["schedule.pipeline"] = "schedule.pipeline",
    };

    private static IReadOnlyList<string> DeclaredCapabilities(string sourceCode)
    {
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (Match match in HostCallPattern().Matches(sourceCode))
            keys.Add(match.Groups[1].Value);
        foreach (Match match in ApiCallPattern().Matches(sourceCode))
            if (
                ApiMethodCapabilities.TryGetValue(
                    $"{match.Groups[1].Value}.{match.Groups[2].Value}",
                    out string? capability
                )
            )
                keys.Add(capability);
        if (TemplateRenderPattern().IsMatch(sourceCode))
            keys.Add("template.render");
        if (GlobalFetchPattern().IsMatch(sourceCode))
            keys.Add("http.fetch");
        foreach (Match match in ActionInvokePattern().Matches(sourceCode))
            if (match.Groups[2].Success)
                keys.Add($"actions.invoke:{match.Groups[2].Value}");
        return [.. keys];
    }

    public Task<Result<ScriptExecutionOutcomeResult>> ExecuteAsync(
        ScriptExecutionRequest request,
        ScriptCapabilityGrant grant,
        IScriptHostBridge bridge,
        CancellationToken cancellationToken = default
    )
    {
        Dictionary<string, string> vars = new(request.Inputs.Variables, StringComparer.Ordinal);
        StringBuilder output = new();
        List<string> logLines = [];
        int droppedLogLines = 0;
        HashSet<string> grantedKeys = new(grant.Granted.Select(g => g.Key), StringComparer.Ordinal);
        int hostCalls = 0;
        bool stopPipeline = false;
        ScriptExecutionOutcome outcome;
        string? error = null;
        ScriptSourcePosition? errorPosition = null;
        // Set when the last host call ran past its own deadline; the bridge never saw that failure, so
        // last.error reports it from here until the next host call.
        ScriptHostError? deadlineError = null;
        // Every host call the script made, in order, timed where it ran; and whether one of them threw.
        List<HostCallRecord> hostCallLog = [];
        bool hostCallFaulted = false;
        RunFailureShape? failureShape = null;

        // The script's own run time is bounded by WallClockMs; the clock pauses while a host call waits.
        using ScriptRunClock clock = new(request.Budget.WallClockMs, cancellationToken);
        ScriptTimerQueue timers = new(TimeProvider.System);

        try
        {
            Engine engine = JintEngineFactory.CreateHardened(request.Budget, clock.Token);
            engine.SetValue("__timerAdd", (Func<JsValue, double, bool, JsValue, int>)timers.Add);
            engine.SetValue("__timerClear", (Action<double>)timers.Clear);
            engine.SetValue("__randomHex", (Func<int, string>)RandomHex);
            Stopwatch runWatch = Stopwatch.StartNew();
            engine.SetValue("__nowMs", (Func<double>)(() => runWatch.Elapsed.TotalMilliseconds));

            engine.SetValue(
                "__getVar",
                (Func<string, string?>)(k => vars.TryGetValue(k, out string? v) ? v : null)
            );
            // string? on the value: guest code reaches __setVar directly and Jint hands a JS null straight
            // through, so the coalesce is real defence — typed non-null it read as redundant.
            engine.SetValue(
                "__setVar",
                (Action<string, string?>)((k, v) => vars[k] = v ?? string.Empty)
            );
            engine.SetValue(
                "__log",
                (Action<string, string>)(
                    (level, text) =>
                    {
                        if (logLines.Count >= MaxLogLines)
                            droppedLogLines++;
                        else
                        {
                            string line = level.Length == 0 ? text : $"{level}: {text}";
                            logLines.Add(line);
                            request.OnConsoleLine?.Invoke(line);
                        }
                    }
                )
            );
            engine.SetValue(
                "__send",
                (Action<string>)(
                    m =>
                    {
                        Append(output, m, request.Budget.MaxOutputBytes);
                        request.OnBotSend?.Invoke(m);
                    }
                )
            );
            engine.SetValue("__stop", (Action)(() => stopPipeline = true));
            engine.SetValue(
                "__call",
                (Func<string, string, string?>)(
                    (key, argsJson) =>
                    {
                        // Reading the script's own last error is not a capability and costs no host call.
                        bool isLastError = key == ScriptHostErrorCodes.LastErrorKey;
                        if (!isLastError && !grantedKeys.Contains(key))
                            throw new ScriptCapabilityDeniedException(key);
                        if (!isLastError && ++hostCalls > request.Budget.MaxHostCalls)
                            throw new ScriptHostBudgetException();
                        IReadOnlyList<string> a =
                            JsonConvert.DeserializeObject<List<string>>(argsJson) ?? [];
                        HostImportDelegate host = bridge.Resolve(key);
                        if (isLastError)
                            return deadlineError?.ToJson() ?? host(key, a, clock.Token);
                        deadlineError = null;
                        Stopwatch watch = Stopwatch.StartNew();
                        string? hostFault = "The host call did not return.";
                        try
                        {
                            HostCallAnswer answer = clock.WaitOnHost(() =>
                                CallWithDeadline(
                                    host,
                                    key,
                                    a,
                                    request.Budget.MaxHostCallMs,
                                    cancellationToken
                                )
                            );
                            deadlineError = answer.DeadlineError;
                            hostFault = Capped(
                                answer.DeadlineError?.Message ?? bridge.LastErrorMessage
                            );
                            return answer.Value;
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            hostCallFaulted = true;
                            throw;
                        }
                        finally
                        {
                            hostCallLog.Add(
                                new(
                                    key,
                                    (int)watch.ElapsedMilliseconds,
                                    hostFault is null,
                                    hostFault
                                )
                            );
                        }
                    }
                )
            );
            engine.SetValue("__argsJson", JsonConvert.SerializeObject(request.Inputs.Args));
            engine.SetValue("__settingsJson", request.Inputs.SettingsJson);
            // Genuinely blocks the calling thread for up to MaxSleepMs — Jint has no event loop to resume a
            // suspended script on, so this is the honest cost of NomNomz.time.sleep, not a Task.Delay a caller can
            // await around it. Clamped so one call can never claim the whole per-execution wall-clock budget on
            // its own; Task.Delay (not Thread.Sleep) so the SAME run-clock token that bounds the rest of the
            // execution also cuts a sleep short the instant the script's own budget expires, surfacing as the
            // usual ScriptExecutionOutcome.Timeout below rather than a second, uncancellable wait. A sleep is
            // the script's own time, never a host-call wait: it is not paused out of the budget or the meter.
            engine.SetValue(
                "__sleep",
                (Action<double>)(
                    ms =>
                        Task.Delay(
                                TimeSpan.FromMilliseconds(Math.Clamp(ms, 0, MaxSleepMs)),
                                clock.Token
                            )
                            .GetAwaiter()
                            .GetResult()
                )
            );

            engine.Execute(Bootstrap, BootstrapSourceName);
            engine.Execute(request.CompiledJs, ScriptSourceName);
            // A timer's wait is the script's own time, like NomNomz.time.sleep: the run clock cuts it short at the budget.
            timers.Drain(engine, until => Task.Delay(until, clock.Token).GetAwaiter().GetResult());
            outcome = ScriptExecutionOutcome.Success;
        }
        catch (ScriptHostBudgetException)
        {
            outcome = ScriptExecutionOutcome.HostBudgetExceeded;
            error = "Host-call budget exceeded.";
            failureShape = new(
                RunFailureKind.Limit,
                "script.max_host_calls",
                request.Budget.MaxHostCalls
            );
        }
        catch (ScriptCapabilityDeniedException ex)
        {
            outcome = ScriptExecutionOutcome.Denied;
            error = $"Capability denied: {ex.CapabilityKey}.";
            failureShape = new(RunFailureKind.Permission);
        }
        // Before the time budget below: a regex timeout is a TimeoutException too, and it is a different limit.
        catch (Exception ex)
            when (!hostCallFaulted && ex.GetBaseException() is RegexMatchTimeoutException)
        {
            outcome = ScriptExecutionOutcome.Timeout;
            error = "A regular expression ran longer than its 1 second limit.";
            failureShape = new(
                RunFailureKind.Timeout,
                "script.regex_ms",
                JintEngineFactory.RegexTimeoutMs
            );
        }
        catch (Exception ex)
            when (ex is TimeoutException or ExecutionCanceledException or OperationCanceledException
            )
        {
            outcome = ScriptExecutionOutcome.Timeout;
            error = timers.HasInterval switch
            {
                true =>
                    "Execution exceeded its time budget while an interval was still set. Call clearInterval when the work is done.",
                false => "Execution exceeded its time budget.",
            };
            failureShape = TimeLimitShape(ex, request.Budget, cancellationToken);
        }
        catch (Exception ex)
            when (ex
                    is StatementsCountOverflowException
                        or MemoryLimitExceededException
                        or RecursionDepthOverflowException
            )
        {
            outcome = ScriptExecutionOutcome.Faulted;
            error = "Execution exceeded a resource limit.";
            failureShape = ResourceLimitShape(ex, request.Budget);
        }
        catch (JavaScriptException ex)
        {
            outcome = ScriptExecutionOutcome.Faulted;
            error = ex.Message;
            errorPosition = LocateRuntimeError(ex, request.CompiledJs);
            failureShape = new(RunFailureKind.ScriptError);
        }
        catch (Exception ex)
        {
            // Fail-closed: never surface a sandbox escape / host exception to the caller; only the server log sees it.
            _logger.LogWarning(
                ex,
                "Script execution {ExecutionId} for channel {Channel} faulted outside the script.",
                request.ExecutionId,
                grant.BroadcasterId
            );
            outcome = ScriptExecutionOutcome.Faulted;
            error = "Script execution faulted.";
            failureShape = new(
                hostCallFaulted ? RunFailureKind.HostCallError : RunFailureKind.ScriptError
            );
        }
        clock.Stop();
        if (droppedLogLines > 0)
            logLines.Add($"{droppedLogLines} more console line(s) not shown.");

        return Task.FromResult(
            Result.Success(
                new ScriptExecutionOutcomeResult(
                    outcome,
                    clock.ScriptMs,
                    hostCalls,
                    vars,
                    output.Length == 0 ? null : output.ToString(),
                    StopPipeline: stopPipeline,
                    error,
                    logLines,
                    errorPosition,
                    clock.HostWaitMs,
                    hostCallLog,
                    failureShape
                )
            )
        );
    }

    // Longest refusal reason a run keeps per host call; the full text stays in the script's own last.error.
    private const int MaxHostCallErrorLength = 300;

    private static string? Capped(string? message) =>
        (message is null || message.Length <= MaxHostCallErrorLength) switch
        {
            true => message,
            false => message[..MaxHostCallErrorLength],
        };

    // The outside token ending the run is a cancel; the engine's own backstop timer is the whole-run cap;
    // anything else is the script's own run clock.
    private static RunFailureShape TimeLimitShape(
        Exception ex,
        ScriptResourceBudget budget,
        CancellationToken cancellationToken
    )
    {
        if (cancellationToken.IsCancellationRequested)
            return new(RunFailureKind.Canceled);

        return (ex is TimeoutException) switch
        {
            true => new(RunFailureKind.Timeout, "script.max_run_ms", budget.MaxRunMs),
            false => new(RunFailureKind.Timeout, "script.wall_clock_ms", budget.WallClockMs),
        };
    }

    private static RunFailureShape ResourceLimitShape(Exception ex, ScriptResourceBudget budget) =>
        ex switch
        {
            StatementsCountOverflowException => new(
                RunFailureKind.Limit,
                "script.max_statements",
                budget.MaxFuelOrStatements
            ),
            MemoryLimitExceededException => new(
                RunFailureKind.Limit,
                "script.max_memory_bytes",
                budget.MaxMemoryBytes
            ),
            _ => new(
                RunFailureKind.Limit,
                "script.max_recursion_depth",
                JintEngineFactory.MaxRecursionDepth
            ),
        };

    private sealed record HostCallAnswer(string? Value, ScriptHostError? DeadlineError);

    // One host call under its own deadline. Past the deadline only that call fails, the way a refused call does:
    // the script gets null and last.error says why. The caller's own cancellation still ends the whole run.
    private static HostCallAnswer CallWithDeadline(
        HostImportDelegate host,
        string key,
        IReadOnlyList<string> args,
        int deadlineMs,
        CancellationToken cancellationToken
    )
    {
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        deadline.CancelAfter(TimeSpan.FromMilliseconds(deadlineMs));
        try
        {
            return new(host(key, args, deadline.Token), null);
        }
        catch (OperationCanceledException)
            when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return Late(key, deadlineMs);
        }
    }

    // An action call promises a result object, so it gets a failed one; any other call gets null.
    private static HostCallAnswer Late(string key, int deadlineMs)
    {
        ScriptHostError error = new(
            ScriptHostErrorCodes.UpstreamFailed,
            $"{key} took longer than its {deadlineMs} ms limit."
        );
        return ScriptActionInvoker.ActionTypeOf(key) switch
        {
            null => new(null, error),
            _ => new(ScriptActionInvoker.FailedResultJson(error.Message), error),
        };
    }

    // Random bytes for crypto.getRandomValues and crypto.randomUUID, as lowercase hex; the JS side caps the count.
    private static string RandomHex(int byteCount) =>
        Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(Math.Clamp(byteCount, 0, 65_536)));

    // The Jint source names, so a runtime location tells the author's script apart from the sandbox's own helpers.
    private const string BootstrapSourceName = "nnz-bootstrap";
    private const string ScriptSourceName = "script";

    // A bundle position (both numbers from 1) in the author's own file, through the bundle's source map. A bundle
    // without a map (plain JavaScript run directly) is already the author's source.
    private static ScriptSourcePosition ToSourcePosition(string bundle, int line, int column) =>
        ScriptSourceMap.FromBundle(bundle)?.Map(line, column) ?? new(null, line, column);

    // Where in the author's source a runtime error happened: the throw site when it is in the script, else the
    // innermost script frame of the stack (a sandbox helper such as a missing-argument check throws from inside
    // the bootstrap, but the author's call is the place to fix). Null when no script frame is on the stack.
    private static ScriptSourcePosition? LocateRuntimeError(JavaScriptException ex, string bundle)
    {
        if (
            JintException.TryGetJavaScriptLocation(ex, out Acornima.SourceLocation location)
            && location.SourceFile == ScriptSourceName
        )
            return ToSourcePosition(bundle, location.Start.Line, location.Start.Column + 1);

        Match frame = ScriptFrame().Match(ex.JavaScriptStackTrace ?? "");
        return frame.Success switch
        {
            true => ToSourcePosition(
                bundle,
                int.Parse(frame.Groups["line"].Value),
                int.Parse(frame.Groups["column"].Value)
            ),
            false => null,
        };
    }

    [GeneratedRegex(@"\(?script:(?<line>\d+):(?<column>\d+)\)?")]
    private static partial Regex ScriptFrame();

    private static void Append(StringBuilder output, string message, long maxBytes)
    {
        if (output.Length >= maxBytes)
            return;
        int room = (int)Math.Min(maxBytes - output.Length, message.Length);
        output.Append(message, 0, room);
    }

    private sealed class ScriptHostBudgetException : Exception;

    private sealed class ScriptCapabilityDeniedException(string capabilityKey) : Exception
    {
        public string CapabilityKey { get; } = capabilityKey;
    }
}

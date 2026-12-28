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

// The overlay SDK (window.NomNomz) as the editor preview runs it: the same surface as /overlay/sdk.js, with no
// hub behind it. The editor drives it over postMessage (__nnzFire, __nnzSettings), and everything the widget
// does that would reach the bot — an action, a claim, an error — is reported back to the editor as
// __nnzPreview instead of being performed. Injected as a classic script before the widget bundle, after the
// WIDGET_* globals.
(function () {
  var handlers = {};
  var anyHandlers = [];
  var settingsHandlers = [];
  // The editor runs the live SDK's settings-values.js before this script.
  var settingsValues = window.__nnzSettingsValues(window.WIDGET_SETTINGS);
  var currentSettings = settingsValues.values;

  function tell(entry) {
    try { window.parent.postMessage({ __nnzPreview: entry }, "*"); } catch (_) {}
  }

  function describe(e) {
    return (e && e.message) || String(e);
  }

  // A throwing handler never stops the others, and the editor shows where it threw.
  function run(where, fn, a, b, c) {
    try { fn(a, b, c); } catch (e) { tell({ kind: "error", message: where + ": " + describe(e), stack: (e && e.stack) ? String(e.stack) : "" }); }
  }

  // The events the widget listens to now, as the live SDK reports them to the bot ("*" for onAny). Told once the
  // widget's own scripts ran, then on every change, so the editor lists what the widget really receives.
  var scriptsRan = false;
  function tellSubscriptions() {
    if (!scriptsRan) return;
    var events = Object.keys(handlers).filter(function (type) { return handlers[type].length > 0; });
    tell({ kind: "subscriptions", events: anyHandlers.length > 0 ? events.concat("*") : events });
  }
  window.addEventListener("DOMContentLoaded", function () { scriptsRan = true; tellSubscriptions(); });

  function on(type, fn) { if (typeof fn === "function") { (handlers[type] = handlers[type] || []).push(fn); tellSubscriptions(); } return api; }
  function off(type, fn) { var l = handlers[type]; if (l) { handlers[type] = l.filter(function (h) { return h !== fn; }); tellSubscriptions(); } return api; }
  function onAny(fn) { if (typeof fn === "function") { anyHandlers.push(fn); tellSubscriptions(); } return api; }
  function onSettings(fn) {
    if (typeof fn === "function") { settingsHandlers.push(fn); run("onSettings handler", fn, currentSettings); }
    return api;
  }
  // The form is read from this call's source at build time; here it returns the values.
  var defineSettings = settingsValues.define;

  // The preview has no bot, so it sends no seed frames: every event it emits is a live one.
  function emit(type, data) {
    var meta = { replay: false };
    (handlers[type] || []).forEach(function (fn) { run("on('" + type + "') handler", fn, data, type, meta); });
    anyHandlers.forEach(function (fn) { run("onAny handler", fn, type, data, meta); });
  }

  function applySettings(s) {
    if (!s || typeof s !== "object") return;
    settingsValues.apply(s);
    // The editor runs the live SDK's look script (overlay-look.js) before this one and leaves it here.
    if (typeof window.__nnzApplyLook === "function") window.__nnzApplyLook(currentSettings);
    settingsHandlers.forEach(function (fn) { run("onSettings handler", fn, currentSettings); });
  }

  // Recorded, never run: the preview has no bot. Resolves as a successful action so the widget's own flow
  // continues the way it would live.
  function invokeAction(actionType, params, variables) {
    var type = String(actionType).toLowerCase();
    if (type === REAL_ACTION) return synthesize(params || {}, variables);
    if (type === "play_tts") return speak(params || {}, variables);
    tell({ kind: "action", actionType: String(actionType), params: params || null, variables: variables || null });
    return Promise.resolve({ success: true, output: null, error: null, errorCode: null, variables: {} });
  }

  // The one thing a preview asks the bot for: a speech clip, through the editor's host bridge. The host answers by
  // request id, and the action is logged once it ran.
  var REAL_ACTION = "tts_synthesize";
  var ACTION_TIMEOUT_MS = 20000;
  var pendingActions = {};
  var nextActionId = 0;

  function failure(code, error) {
    return { success: false, output: null, error: error || code, errorCode: code, variables: {} };
  }

  function runRealAction(actionType, params, variables) {
    return new Promise(function (resolve) {
      var requestId = "pa-" + (++nextActionId);
      var wait = window.__nnzPreviewActionTimeoutMs > 0 ? window.__nnzPreviewActionTimeoutMs : ACTION_TIMEOUT_MS;
      var timer = setTimeout(function () {
        delete pendingActions[requestId];
        finish(failure("PREVIEW_ACTION_TIMEOUT"));
      }, wait);
      function finish(result) {
        clearTimeout(timer);
        if (!result.success) console.error(actionType + " " + result.errorCode + (result.error && result.error !== result.errorCode ? ": " + result.error : ""));
        tell({ kind: "action", actionType: actionType, params: params || null, variables: variables || null, ran: true, errorCode: result.success ? null : result.errorCode });
        resolve(result);
      }
      pendingActions[requestId] = function (reply) {
        finish({
          success: reply.success === true,
          output: reply.output == null ? null : reply.output,
          error: reply.error == null ? null : reply.error,
          errorCode: reply.errorCode == null ? null : reply.errorCode,
          variables: reply.variables && typeof reply.variables === "object" ? reply.variables : {},
        });
      };
      // The host makes clips only: play_tts asks for the same clip tts_synthesize makes.
      tell({ kind: "previewAction", requestId: requestId, actionType: REAL_ACTION,params: params || null, variables: variables || null });
    });
  }

  // Live, the TTS Caption page plays the speech. A preview plays it here, one clip after another, so nothing
  // from a preview is ever heard on stream.
  var lastSpeech = Promise.resolve();
  var clips = {};

  function fill(text, variables) {
    return String(text == null ? "" : text).replace(/\{([^{}]+)\}/g, function (whole, name) {
      var value = (variables || {})[name.trim()];
      return value == null ? whole : String(value);
    });
  }

  function clipKey(params, variables) {
    return JSON.stringify([fill(params.text, variables), fill(params.voice, variables), Number(fill(params.rate, variables)) || 0, Number(params.pitch) || 0]);
  }

  function makeClip(actionType, params, variables) {
    var made = runRealAction(actionType, params, variables);
    var key = clipKey(params, variables);
    clips[key] = made;
    made.then(function (result) { if (!result.success) delete clips[key]; });
    return made;
  }

  function playClip(result, pauseMs) {
    var url = result.variables["tts.audioUrl"];
    if (!url) return;
    lastSpeech = lastSpeech.then(function () {
      return new Promise(function (resolve) {
        function done() { if (pauseMs > 0) setTimeout(resolve, pauseMs); else resolve(); }
        var audio = new Audio(url);
        audio.onended = done;
        audio.onerror = done;
        var started = audio.play();
        if (started && started.catch) started.catch(function (e) { console.error("play_tts: " + describe(e)); done(); });
      });
    });
  }

  function synthesize(params, variables) {
    var playsOnAudio = String(params.play_on_audio).toLowerCase() === "true";
    var sent = Object.assign({}, params);
    delete sent.play_on_audio;
    return makeClip(REAL_ACTION, sent, variables).then(function (result) {
      if (playsOnAudio && result.success) playClip(result, 0);
      return result;
    });
  }

  // The spoken parts of a play_tts call. A part with only a pause adds silence after the part before it.
  function speechParts(params, variables) {
    if (params.segments == null || params.segments === "") return [{ params: params, pauseMs: 0 }];
    var list = params.segments;
    if (typeof list === "string") {
      try { list = JSON.parse(list.trim().charAt(0) === "[" ? list : fill(list, variables)); } catch (_) { return []; }
    }
    var parts = [];
    (Array.isArray(list) ? list : []).forEach(function (item) {
      if (item.text != null) parts.push({ params: Object.assign({}, item, { voice: item.voice || params.voice }), pauseMs: 0 });
      else if (parts.length > 0) parts[parts.length - 1].pauseMs += Number(fill(item.pause, variables)) || 0;
    });
    return parts;
  }

  // A line the widget already made with tts_synthesize plays from that clip, so it starts on time.
  function speak(params, variables) {
    var parts = speechParts(params, variables);
    if (parts.length === 0) return Promise.resolve(failure("PREVIEW_ACTION_FAILED", "play_tts has no text to speak."));
    var made = parts.map(function (part) {
      var ready = clips[clipKey(part.params, variables)];
      if (ready) {
        tell({ kind: "action", actionType: "play_tts", params: part.params, variables: variables || null, ran: true, errorCode: null });
        return ready;
      }
      var sent = { text: part.params.text };
      ["voice", "rate", "pitch"].forEach(function (name) {
        var value = fill(part.params[name], variables);
        if (value !== "") sent[name] = value;
      });
      return makeClip("play_tts", sent, variables);
    });
    return Promise.all(made).then(function (results) {
      var failed = results.filter(function (result) { return !result.success; })[0];
      if (failed) return failed;
      var durationMs = 0;
      results.forEach(function (result, i) {
        durationMs += (Number(result.variables["tts.durationMs"]) || 0) + parts[i].pauseMs;
        playClip(result, parts[i].pauseMs);
      });
      var answer = { success: true, output: null, error: null, errorCode: null, variables: { "tts.durationMs": String(durationMs), "tts.voiceId": results[0].variables["tts.voiceId"] || "" } };
      return String(params.mode).toLowerCase() === "sync" ? lastSpeech.then(function () { return answer; }) : answer;
    });
  }

  // One preview is the only open copy, so it always wins the claim.
  function claim(key) {
    tell({ kind: "claim", key: String(key) });
    return Promise.resolve(true);
  }

  // A preview plays nothing for the bot, so there is nothing to report; it resolves as accepted.
  function reportYouTubePlayerState() {
    return Promise.resolve(true);
  }

  // A preview plays nothing for the bot, so there is nothing to report; it resolves as accepted.
  function reportMediaSharePlayerState() {
    return Promise.resolve(true);
  }

  // An Error carries its stack, which the editor maps back to a file and line. A plain message has none.
  function report(error) {
    var isError = error && typeof error === "object" && typeof error.message === "string";
    tell({ kind: "error", message: isError ? error.message : String(error), stack: isError ? String(error.stack || "") : "" });
  }

  // One console argument as the author would read it: text as is, an object as JSON, an Error as its stack.
  function show(value) {
    if (typeof value === "string") return value;
    if (value instanceof Error) return String(value.stack || value.message);
    if (value === undefined) return "undefined";
    if (typeof value === "function" || typeof value === "symbol" || typeof value === "bigint") return String(value);
    try { return JSON.stringify(value); } catch (_) { return String(value); }
  }

  // Every console level also goes to the editor's Console panel; the browser console still gets it too.
  ["log", "info", "warn", "error", "debug"].forEach(function (level) {
    var original = window.console && window.console[level];
    if (typeof original !== "function") return;
    window.console[level] = function () {
      var parts = Array.prototype.slice.call(arguments).map(show);
      tell({ kind: "console", level: level, text: parts.join(" "), stack: String(new Error().stack || ""), at: Date.now() });
      return original.apply(window.console, arguments);
    };
  });

  window.addEventListener("error", function (e) { report((e && e.error) || (e && e.message) || "script error"); });
  window.addEventListener("unhandledrejection", function (e) { report((e && e.reason) || "unhandled rejection"); });

  window.addEventListener("message", function (ev) {
    var m = ev.data;
    if (!m) return;
    if (m.__nnzFire) emit(m.__nnzFire.type, m.__nnzFire.data == null ? {} : m.__nnzFire.data);
    else if (m.__nnzSettings) applySettings(m.__nnzSettings);
    else if (m.__nnzLive) {
      window.WIDGET_PREVIEW_NOW_PLAYING = m.__nnzLive.nowPlaying || null;
      window.WIDGET_PREVIEW_QUEUE = m.__nnzLive.queue || null;
    }
    else if (m.__nnzPreviewActionResult) {
      var answer = pendingActions[m.__nnzPreviewActionResult.requestId];
      if (answer) { delete pendingActions[m.__nnzPreviewActionResult.requestId]; answer(m.__nnzPreviewActionResult); }
    }
  });

  // Data reads answer with fixtures and never touch the network. Each call is shown to the author like an action.
  var FIXTURE_STREAM_WINDOW = {
    id: "preview",
    startedAt: "2026-01-01T18:00:00Z",
    endedAt: null,
    title: "Preview stream",
    game: "Preview game",
  };

  var FIXTURE_NOW_PLAYING = {
    provider: "spotify",
    track: "Preview Track",
    artist: "Preview Artist",
    artUrl: "",
    trackUri: "",
    requestedBy: "",
    requestedByColor: null,
    durationMs: 200000,
    progressMs: 60000,
    isPlaying: true,
  };

  function readData(what, key, answer, live) {
    tell({ kind: "data", what: what, key: key == null ? null : String(key), live: live === true });
    return Promise.resolve(answer);
  }

  // The editor injects the channel's real music state (WIDGET_PREVIEW_NOW_PLAYING, WIDGET_PREVIEW_QUEUE) in the shape
  // the live reads answer, and posts a fresh one (__nnzLive) when the song changes. Nothing injected, or nothing
  // playing, answers the fixture.
  function nowPlaying() {
    var real = window.WIDGET_PREVIEW_NOW_PLAYING;
    return real ? readData("nowPlaying", null, real, true) : readData("nowPlaying", null, FIXTURE_NOW_PLAYING);
  }
  function queue() {
    var real = window.WIDGET_PREVIEW_QUEUE;
    return Array.isArray(real) ? readData("queue", null, real, true) : readData("queue", null, []);
  }
  function storage(key) { return readData("storage", key, null); }
  // The editor injects the server's sample of a stream's numbers (WIDGET_PREVIEW_STATS, the raid_recap.show sample), so a
  // preview shows the same filled stream the live gallery does. Like the live read, it answers only the metrics asked for,
  // and every metric when none is named.
  function streamStats(options) {
    var metrics = options && options.metrics ? options.metrics : [];
    var sample = window.WIDGET_PREVIEW_STATS;
    var answer = { stream: (sample && sample.stream) || FIXTURE_STREAM_WINDOW };
    var wanted = metrics.length ? metrics : Object.keys(sample || {});
    wanted.forEach(function (key) { if (sample && sample[key] != null) answer[key] = sample[key]; });
    return readData("streamStats", metrics.join(","), answer);
  }
  // The same real pack files as /overlay/sdk.js. This frame has no address of its own, so paths start from its base
  // address (the editor's own origin), and the bot lets any page read a pack file.
  var PACK_PATH = "/overlay/drop-packs/";
  function readPackFile(url) {
    return fetch(url).then(function (r) {
      if (!r.ok) throw new Error("drop pack request failed: " + r.status);
      return r;
    });
  }
  function dropPack(id) {
    tell({ kind: "data", what: "dropPack", key: id == null ? null : String(id) });
    var url = new URL(PACK_PATH + encodeURIComponent(String(id || "parachute")) + "/pack.json", document.baseURI).href;
    return readPackFile(url)
      .then(function (r) { return r.json(); })
      .then(function (manifest) { return { url: url, manifest: manifest }; });
  }
  function dropArt(url) {
    tell({ kind: "data", what: "dropArt", key: url == null ? null : String(url) });
    var target = new URL(String(url), document.baseURI);
    if (target.origin !== new URL(document.baseURI).origin || target.pathname.indexOf(PACK_PATH) !== 0)
      return Promise.reject(new Error("not a drop pack file: " + target.pathname));
    return readPackFile(target.href).then(function (r) { return r.text(); });
  }
  function playbackToken() {
    tell({ kind: "data", what: "spotify.playbackToken", key: null });
    return Promise.resolve({ error: "error" });
  }
  // The preview has no channel to resolve helpers against, so it reports the call and returns the text unchanged.
  function renderTemplate(template) {
    tell({ kind: "data", what: "template.render", key: null });
    return Promise.resolve(String(template));
  }

  // The preview loads no video: a sample clip without a picture runs on a clock instead. It plays, pauses, seeks and
  // ends like a real clip, and a stopped clip reports nothing, as in the live clip controller.
  var SAMPLE_CLIP_SECONDS = 30;
  function sampleClipClock(onEnd) {
    var position = 0;
    var startedAt = null;
    var endTimer = 0;
    function seconds() {
      return startedAt === null ? position : position + (Date.now() - startedAt) / 1000;
    }
    function halt() {
      position = Math.min(seconds(), SAMPLE_CLIP_SECONDS);
      startedAt = null;
      clearTimeout(endTimer);
    }
    function run() {
      startedAt = Date.now();
      endTimer = setTimeout(function () { halt(); onEnd(); }, (SAMPLE_CLIP_SECONDS - position) * 1000);
    }
    function seek(target) {
      var wasRunning = startedAt !== null;
      halt();
      position = Math.min(Math.max(0, target), SAMPLE_CLIP_SECONDS);
      if (wasRunning) run();
    }
    return { seconds: seconds, halt: halt, run: run, seek: seek, isRunning: function () { return startedAt !== null; } };
  }
  function sampleClipPlayer(clock, handlers) {
    var level = 100;
    return {
      play: function () {
        if (!clock.isRunning()) {
          clock.run();
          handlers.onPlaying();
        }
        return Promise.resolve();
      },
      pause: function () {
        if (clock.isRunning()) {
          clock.halt();
          if (handlers.onPause) handlers.onPause();
        }
        return Promise.resolve();
      },
      time: function (target) {
        if (target === undefined) return clock.seconds();
        clock.seek(target);
        return Promise.resolve();
      },
      duration: function () { return SAMPLE_CLIP_SECONDS; },
      volume: function (next) {
        if (next === undefined) return level;
        level = next;
        return Promise.resolve();
      },
    };
  }
  function createClipController(containerId, handlers) {
    var clock = sampleClipClock(handlers.onEnded);
    var player;
    function stop() {
      clock.halt();
      clock.seek(0);
      player = undefined;
    }
    return {
      player: function () { return player; },
      play: function (request) {
        stop();
        player = sampleClipPlayer(clock, handlers);
        player.volume(request.volume);
        return player.play();
      },
      stop: stop,
    };
  }
  function loadClipPlayer() {
    tell({ kind: "data", what: "loadClipPlayer", key: null });
    return Promise.resolve({ createClipController: createClipController });
  }

  // Same helper as /overlay/sdk.js.
  function asset(path) {
    var name = String(path).replace(/^(\.?\/)+/, "");
    var links = window.WIDGET_ASSETS || {};
    if (Object.prototype.hasOwnProperty.call(links, name)) return links[name];
    report("asset: this widget has no file '" + name + "'.");
    return "";
  }

  // Same helper and same retry as /overlay/sdk.js, so a preview shows the optimized image the stream will show. The
  // sandboxed preview frame has an opaque origin ("null"): an https address is still wrapped, and the frame's base
  // address (the editor's own origin) resolves the endpoint path.
  var IMAGE_PATH = "/api/v1/overlay/images";
  function pageOrigin() {
    var origin = typeof location !== "undefined" ? location.origin : "";
    return origin && origin !== "null" ? origin : "";
  }
  function image(url, cssPx) {
    var src = url == null ? "" : String(url);
    if (!src || /^(data|blob):/i.test(src) || /\.svg([?#]|$)/i.test(src)) return src;
    var origin = pageOrigin();
    var absolute = src;
    if (/^\/\//.test(src)) absolute = "https:" + src;
    else if (src.charAt(0) === "/") absolute = origin + src;
    else if (!/^[a-z][a-z0-9+.-]*:/i.test(src) && origin) absolute = origin + "/" + src;
    if (!/^https:\/\//i.test(absolute) || absolute.indexOf(origin + IMAGE_PATH + "?") === 0) return src;
    var drawn = Number(cssPx);
    if (!(drawn > 0)) return src;
    var width = Math.min(1024, Math.max(1, Math.ceil(drawn * 2)));
    return IMAGE_PATH + "?src=" + encodeURIComponent(absolute) + "&w=" + width;
  }
  function retryOriginal(e) {
    var img = e && e.target;
    if (!img || img.tagName !== "IMG") return;
    var src = String(img.src || "");
    // The mark holds the address that was retried: Vue reuses an img for the next image, which gets its own retry.
    if (img.getAttribute("data-nnz-image-retried") === src) return;
    var found = src.indexOf(IMAGE_PATH + "?") >= 0 ? /[?&]src=([^&]*)/.exec(src) : null;
    if (!found) return;
    try {
      var original = decodeURIComponent(found[1]);
      img.setAttribute("data-nnz-image-retried", src);
      e.stopPropagation();
      img.src = original;
    } catch (_) {}
  }
  if (typeof document !== "undefined" && document.addEventListener) document.addEventListener("error", retryOriginal, true);

  var api = {
    asset: asset,
    font: function (family) { return window.__nnzFont(family); },
    image: image,
    on: on,
    off: off,
    onAny: onAny,
    onSettings: onSettings,
    defineSettings: defineSettings,
    // The server reads the size from the code (WidgetCanvasDeclaration).
    defineCanvas: function () {},
    reportError: report,
    reportYouTubePlayerState: reportYouTubePlayerState,
    reportMediaSharePlayerState: reportMediaSharePlayerState,
    loadClipPlayer: loadClipPlayer,
    actions: {
      invoke: invokeAction,
      claim: claim,
    },
    data: {
      nowPlaying: nowPlaying,
      queue: queue,
      storage: storage,
      streamStats: streamStats,
      dropPack: dropPack,
      dropArt: dropArt,
    },
    spotify: {
      playbackToken: playbackToken,
    },
    template: {
      render: renderTemplate,
    },
    widget: {
      get id() { return window.WIDGET_ID || "preview"; },
      get name() { return window.WIDGET_NAME || ""; },
    },
    get settings() { return currentSettings; },
  };
  window.NomNomz = api;
})();

<!--
  Music player
  Plays the bot's Spotify and YouTube music. Keep "Control audio via OBS" on, or the stream does not hear it.

  Have fun making changes to this file and make it your own!

  Try this first: turn on the indicator in the settings. Then find .dot in the style part at the bottom
                  and change its width and height from 0.75rem to 2.5rem.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.

  Copyright (c) NoMercy Labs. SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { onMounted, onUnmounted, ref, useTemplateRef, watch } from 'vue';

// The volume and the mute work on both players. The level of !volume comes on top of it for YouTube.
const settings = NomNomz.defineSettings({
  volume: field.number(100, {
    label: 'Volume (0-100)',
    section: 'Behavior',
    min: 0,
    max: 100,
    step: 1,
  }),
  muted: field.toggle(false, {
    label: 'Mute the music on this page',
    section: 'Behavior',
  }),
  showIndicator: field.toggle(false, {
    label: 'Show a status dot (setup only)',
    section: 'Content',
  }),
  enableAudio: field.toggle(true, {
    label: 'Play audio on this page',
    section: 'Behavior',
  }),
  accentColor: field.color('', {
    label: 'Accent color',
    section: 'Appearance',
  }),
});

const spotifyStatus = ref<string>('');
const trackProvider = ref<string>('');
let musicPoll: number | undefined;

// What stops the Spotify sound goes to the bot, which shows it on the Music page: an OBS source of
// one pixel is never looked at. The page knows these sentences by heart (musicPlayerProblems.ts).
const PROBLEMS: Record<string, string> = {
  blocked:
    'Spotify refused the Music Player. Reconnect Spotify, check that the account is Premium, then refresh this source.',
  muted:
    'OBS blocks the sound of the Music Player. Turn on "Control audio via OBS", then refresh this source.',
  error:
    'The Music Player could not start Spotify. Check Spotify Premium, then refresh this source.',
};

watch(spotifyStatus, (status) => {
  const problem = PROBLEMS[status];

  if (problem && settings.enableAudio) {
    NomNomz.reportError(problem);
  }
});

// ── YouTube player (IFrame Player API) ────────────────────────────────────────
// The bot hands the head of the song queue over as `youtube.play`; this page plays it and reports PLAYING,
// PAUSED and ENDED with the position (ms) back to the bot. The player stays mounted while hidden so audio plays
// in card mode too.
interface YouTubePlayerHandle {
  loadVideoById(video: {
    videoId: string;
    startSeconds?: number;
    endSeconds?: number;
  }): void;
  pauseVideo(): void;
  playVideo(): void;
  stopVideo(): void;
  seekTo(seconds: number, allowSeekAhead: boolean): void;
  getCurrentTime(): number;
  getDuration(): number;
  getPlayerState(): number;
  getVideoData(): { video_id: string };
  isMuted(): boolean;
  unMute(): void;
  setVolume(volume: number): void;
}
interface YouTubeStateEvent { data: number; target: YouTubePlayerHandle }
interface YouTubeErrorEvent { data: number; target: YouTubePlayerHandle }
interface YouTubeNamespace {
  Player: new (el: HTMLElement, options: {
    width: string;
    height: string;
    videoId: string;
    playerVars: Record<string, number>;
    events: {
      onReady: (event: { target: YouTubePlayerHandle }) => void;
      onStateChange: (event: YouTubeStateEvent) => void;
      onError: (event: YouTubeErrorEvent) => void;
    };
  }) => YouTubePlayerHandle;
}
declare const YT: YouTubeNamespace;
interface YouTubeWindow extends Window {
  YT?: YouTubeNamespace;
  onYouTubeIframeAPIReady?: () => void;
}

const ytMount = useTemplateRef('ytMount');
// Set only once the player is ready: before onReady the IFrame player has no methods to call.
let ytPlayer: YouTubePlayerHandle | null = null;
let ytApiPromise: Promise<void> | null = null;
// The API is loading or the player is being created; later commands update what it starts with.
let ytStarting = false;
let ytRequestedVideoId: string | null = null;
// The music section of the requested video (SponsorBlock): YouTube starts and ends the video there, and the
// ENDING signal counts down to the section end. Undefined means the whole video.
let ytStartSeconds: number | undefined;
let ytEndSeconds: number | undefined;
// A video was handed over and has not reported PLAYING yet. A seek or pause that arrives meanwhile waits for it:
// YouTube ignores a pause before playback starts, and a paused song is resumed as play + seek + pause.
let ytLoading: boolean = false;
let ytPendingSeekSeconds: number | null = null;
let ytPendingPause: boolean = false;
// The volume (0-100) the streamer asked for with !volume; every video that starts plays at it.
let ytVolume: number = 100;
// A crossfade runs or holds silence: the level (0-100) in place of ytVolume, and the timer that moves it.
let ytFadeLevel: number | null = null;
let ytFadeTimer: number | undefined;
const YT_FADE_TICK_MS: number = 50;

// This page's own level on top of it: YouTube plays at the !volume level scaled by the widget volume (0 while
// muted); Spotify plays at the widget volume alone (the SDK takes 0-1).
function ytLevel(): number {
  return settings.muted
    ? 0
    : Math.round(((ytFadeLevel ?? ytVolume) * settings.volume) / 100);
}

function spotifyLevel(): number {
  return settings.muted
    ? 0
    : settings.volume / 100;
}

// Re-applies the widget level to whichever players exist, so a volume or mute change is heard at once.
function applyLevel(): void {
  ytPlayer?.setVolume(ytLevel());
  spotifyPlayer?.setVolume(spotifyLevel());
}

// IFrame API state codes: 0 ended, 1 playing, 2 paused.
const YT_STATE_NAMES: Record<number, string> = {
  0: 'ENDED',
  1: 'PLAYING',
  2: 'PAUSED',
};
// The bot counts a player silent for 15 s as a closed page with nothing playing, and would then start the next
// request over this one. A playing or paused video is re-reported well inside that window.
const YT_HEARTBEAT_MS: number = 5000;
let ytHeartbeat: number | undefined;
// The bot hears ENDING once, this long before a video ends, so it can bring a paused Spotify song back in time.
const YT_ENDING_LEAD_SECONDS: number = 3;
let ytEndingTimer: number | undefined;
// The video whose ENDING was already reported: a seek or a resume afterwards never reports it a second time.
let ytEndingReportedFor: string | null = null;

function loadYouTubeApi(): Promise<void> {
  if (ytApiPromise)
    return ytApiPromise;

  ytApiPromise = new Promise((resolve, reject) => {
    const page: YouTubeWindow = window;

    if (page.YT) {
      resolve();

      return;
    }

    page.onYouTubeIframeAPIReady = () => resolve();
    const script = document.createElement('script');

    script.src = 'https://www.youtube.com/iframe_api';

    script.onerror = () => {
      ytApiPromise = null;
      reject(new Error('YouTube IFrame API failed to load'));
    };

    document.head.appendChild(script);
  });

  return ytApiPromise;
}

/** An offline page cannot report. The next state change or heartbeat tells the bot again. */
function tellBot(videoId: string, state: string, seconds: number): void {
  const positionMs = Math.round(seconds * 1000);

  NomNomz.reportYouTubePlayerState(videoId, state, positionMs).catch(() => {});
}

function applyPendingYouTubeCommands(player: YouTubePlayerHandle): void {
  ytLoading = false;

  if (ytPendingSeekSeconds !== null) {
    player.seekTo(ytPendingSeekSeconds, true);
  }

  ytPendingSeekSeconds = null;

  if (ytPendingPause) {
    player.pauseVideo();
  }

  ytPendingPause = false;
}

function reportYouTubeState(player: YouTubePlayerHandle, code: number): void {
  // Any state change (pause, buffering after a seek, end) makes the armed ENDING timer wrong; PLAYING arms it anew.
  clearYouTubeEnding();
  const state: string | undefined = YT_STATE_NAMES[code];

  if (!state) return;

  if (state === 'PLAYING') {
    applyPendingYouTubeCommands(player);
    ensureYouTubeAudible(player);
    armYouTubeEnding(player, player.getCurrentTime());
  }

  tellBot(player.getVideoData().video_id, state, player.getCurrentTime());
}

function clearYouTubeEnding(): void {
  if (ytEndingTimer !== undefined) {
    window.clearTimeout(ytEndingTimer);
  }

  ytEndingTimer = undefined;
}

// One timer per video, set for the moment YT_ENDING_LEAD_SECONDS are left. A live stream or a video that has not
// loaded its metadata reports a duration of 0: it has no known end, so nothing is armed. With the lead already
// passed (a seek near the end) the timer fires at once.
function armYouTubeEnding(player: YouTubePlayerHandle, positionSeconds: number): void {
  clearYouTubeEnding();
  const videoId: string = player.getVideoData().video_id;
  const durationSeconds: number = ytEndSeconds ?? player.getDuration();

  if (!(durationSeconds > 0) || ytEndingReportedFor === videoId) return;

  const secondsLeft = durationSeconds - positionSeconds - YT_ENDING_LEAD_SECONDS;
  const delayMs = Math.max(0, secondsLeft * 1000);

  ytEndingTimer = window.setTimeout(() => reportYouTubeEnding(player, videoId), delayMs);
}

function reportYouTubeEnding(player: YouTubePlayerHandle, videoId: string): void {
  ytEndingTimer = undefined;
  ytEndingReportedFor = videoId;
  tellBot(videoId, 'ENDING', player.getCurrentTime());
}

// A page without a user gesture lets YouTube autoplay only muted, and it still reports PLAYING: unmute it, and
// when the page may not make sound at all, show the same "Click to enable audio" button Spotify uses.
function ensureYouTubeAudible(player: YouTubePlayerHandle): void {
  if (!settings.enableAudio) return;

  player.setVolume(ytLevel());

  if (settings.muted) return;

  player.unMute();

  checkAutoplayAllowed().then((allowed) => {
    if (!allowed || player.isMuted()) {
      spotifyStatus.value = 'muted';
    }
  });
}

function reportYouTubeHeartbeat(): void {
  if (!ytPlayer || ytLoading) return;

  const state: string | undefined = YT_STATE_NAMES[ytPlayer.getPlayerState()];

  if (state !== 'PLAYING' && state !== 'PAUSED') return;

  tellBot(ytPlayer.getVideoData().video_id, state, ytPlayer.getCurrentTime());
}

// Embedding disabled (101/150/153), removed or private (100), a bad id (2) or a player fault (5): the video will
// never start, so the bot is told at once and moves on to the next request. The player may not know the video
// id of a video it refused, so the one the bot asked for is reported.
function reportYouTubeError(player: YouTubePlayerHandle, code: number): void {
  const videoId: string = ytRequestedVideoId || player.getVideoData().video_id;

  clearYouTubeEnding();
  ytLoading = false;
  ytPendingSeekSeconds = null;
  ytPendingPause = false;
  console.warn('[music] YouTube player error', code, videoId);
  tellBot(videoId, 'ERROR', 0);
}

async function onYouTubePlay(video: NnzWidgetEventMap['youtube.play']): Promise<void> {
  const videoId: string = video?.videoId || '';

  // Without the audio opt-in the page may not load the YouTube player (its CSP forbids it): stay quiet.
  if (!videoId || !settings.enableAudio) return;

  ytRequestedVideoId = videoId;

  ytStartSeconds = video.startSeconds ?? undefined;
  ytEndSeconds = video.endSeconds ?? undefined;
  ytLoading = true;
  ytPendingSeekSeconds = null;
  ytPendingPause = false;
  stopYouTubeFade();
  clearYouTubeEnding();
  ytEndingReportedFor = null;

  if (ytPlayer) {
    ytPlayer.loadVideoById({
      videoId,
      startSeconds: ytStartSeconds,
      endSeconds: ytEndSeconds,
    });

    return;
  }

  if (ytStarting) return;

  ytStarting = true;

  try {
    await loadYouTubeApi();
  } catch (error) {
    console.error('[music]', error);
    ytStarting = false;

    return;
  }

  if (!ytRequestedVideoId || !ytMount.value) {
    ytStarting = false;

    return;
  }

  const startedWith: string = ytRequestedVideoId;

  new YT.Player(ytMount.value, {
    width: '100%',
    height: '100%',
    videoId: startedWith,
    playerVars: {
      autoplay: 1,
      controls: 0,
      ...(ytStartSeconds === undefined
        ? {}
        : { start: Math.floor(ytStartSeconds) }),
      ...(ytEndSeconds === undefined
        ? {}
        : { end: Math.ceil(ytEndSeconds) }),
    },
    events: {
      onReady: ({ target }) => onYouTubeReady(target, startedWith),
      onStateChange: ({ target, data }) => reportYouTubeState(target, data),
      onError: ({ target, data }) => reportYouTubeError(target, data),
    },
  });
}

// The bot may have stopped the video, or handed over another one, while the player was being created.
function onYouTubeReady(player: YouTubePlayerHandle, startedWith: string): void {
  ytPlayer = player;
  ytStarting = false;

  if (!ytRequestedVideoId) {
    player.stopVideo();
  } else if (ytRequestedVideoId !== startedWith) {
    player.loadVideoById({
      videoId: ytRequestedVideoId,
      startSeconds: ytStartSeconds,
      endSeconds: ytEndSeconds,
    });
  }
}

// The player's own state changes then report PAUSED / PLAYING back to the bot.
function onYouTubePause(): void {
  if (ytLoading || !ytPlayer) {
    ytPendingPause = true;

    return;
  }

  ytPlayer.pauseVideo();
}

function onYouTubeResume(): void {
  ytPendingPause = false;
  ytPlayer?.playVideo();
}

// Right after `youtube.play` the new video is still loading, so the position is held until it reports PLAYING.
function onYouTubeSeek(data: NnzWidgetEventMap['youtube.seek']): void {
  if (typeof data?.positionMs !== 'number') return;

  const seconds: number = data.positionMs / 1000;

  if (ytLoading || !ytPlayer) {
    ytPendingSeekSeconds = seconds;

    return;
  }

  ytPlayer.seekTo(seconds, true);

  // A playing video has a new end time; a paused one is armed again when it resumes.
  if (YT_STATE_NAMES[ytPlayer.getPlayerState()] === 'PLAYING') {
    armYouTubeEnding(ytPlayer, seconds);
  }
}

function onYouTubeVolume(data: NnzWidgetEventMap['youtube.volume']): void {
  if (typeof data?.percent !== 'number') return;

  const wanted = Math.round(data.percent);
  const percent = Math.min(100, Math.max(0, wanted));
  const fadeMs = Math.round(data.fadeMs || 0);

  if (fadeMs > 0) {
    fadeYouTube(percent, fadeMs);

    return;
  }

  stopYouTubeFade();
  ytVolume = percent;
  ytPlayer?.setVolume(ytLevel());
}

// A crossfade between Spotify and a video: the bot asks for one ramp and this page runs it, so the video needs no
// volume call per step. A fade up sets the level the streamer hears from now on; a fade to 0 holds the silence
// until the next video, a stop or a plain volume change, and leaves the level the streamer set.
function fadeYouTube(percent: number, fadeMs: number): void {
  const from: number = ytFadeLevel ?? ytVolume;

  stopYouTubeFade();

  if (percent > 0) {
    ytVolume = percent;
  }

  const startedAt: number = Date.now();

  function set(level: number): void {
    ytFadeLevel = level;
    ytPlayer?.setVolume(ytLevel());
  }

  set(from);

  ytFadeTimer = window.setInterval(() => {
    const progress: number = Math.min(1, (Date.now() - startedAt) / fadeMs);

    set(Math.round(from + (percent - from) * progress));

    if (progress < 1) return;

    window.clearInterval(ytFadeTimer);
    ytFadeTimer = undefined;

    // A fade up ends at the level the streamer set; a fade to 0 keeps holding the silence.
    if (percent > 0) {
      ytFadeLevel = null;
    }
  }, YT_FADE_TICK_MS);
}

function stopYouTubeFade(): void {
  if (ytFadeTimer !== undefined) {
    window.clearInterval(ytFadeTimer);
  }

  ytFadeTimer = undefined;
  ytFadeLevel = null;
}

// stopVideo() emits state 5 (cued), which YT_STATE_NAMES ignores, so the end is reported explicitly.
// With handoff the bot already knows about the end, so nothing is reported.
function onYouTubeStop(data?: { handoff?: boolean } | null): void {
  const requested: string | null = ytRequestedVideoId;
  const handoff = data?.handoff;

  ytRequestedVideoId = null;
  ytLoading = false;
  ytPendingSeekSeconds = null;
  ytPendingPause = false;
  stopYouTubeFade();
  clearYouTubeEnding();

  if (!ytPlayer) {
    // Stopped before the player was ready: onYouTubeReady stops it, and the bot still hears the end.
    if (requested && !handoff) {
      tellBot(requested, 'ENDED', 0);
    }

    return;
  }

  const videoId: string = ytPlayer.getVideoData().video_id;
  const seconds = ytPlayer.getCurrentTime();

  ytPlayer.stopVideo();

  if (handoff) return;

  tellBot(videoId, 'ENDED', seconds);
}

// ── Spotify Connect device (Spotify Web Playback SDK) ─────────────────────────
// Requires Spotify Premium and the streamer having reconnected Spotify with the "streaming" scope
// (surfaced here via spotifyStatus === 'blocked'). Registering the SDK player makes this OBS source a
// selectable device in Spotify Connect — it does NOT transfer playback to itself; the streamer picks the
// active device themselves, same as switching between a phone and a desktop app.

// The slice of the Spotify Web Playback SDK this widget uses (the SDK ships no TypeScript declarations here).
interface SpotifyPlayer {
  addListener(event: string, listener: (arg: { message: string }) => void): boolean;
  connect(): Promise<boolean>;
  disconnect(): void;
  setVolume(volume: number): Promise<void>;
}
interface SpotifyPlayerOptions {
  name: string;
  getOAuthToken: (cb: (token: string) => void) => void;
  volume: number;
}
interface SpotifyNamespace { Player: new (options: SpotifyPlayerOptions) => SpotifyPlayer }
interface OverlayWindow extends Window {
  Spotify?: SpotifyNamespace;
  onSpotifyWebPlaybackSDKReady?: () => void;
  AudioContext?: typeof AudioContext;
  webkitAudioContext?: typeof AudioContext;
}
const overlayWindow: OverlayWindow = window;

let spotifyPlayer: SpotifyPlayer | null = null;
let sdkLoadPromise: Promise<void> | null = null;
let spotifyAttempt: Promise<void> | null = null;
let spotifyGeneration = 0;

async function fetchPlaybackToken(): Promise<string | null> {
  const answer = await NomNomz.spotify.playbackToken();

  if ('token' in answer)
    return answer.token;

  spotifyStatus.value = answer.error;

  return null;
}

function loadSpotifySdk(): Promise<void> {
  if (sdkLoadPromise)
    return sdkLoadPromise;

  sdkLoadPromise = new Promise((resolve, reject) => {
    if (overlayWindow.Spotify) {
      resolve();

      return;
    }

    overlayWindow.onSpotifyWebPlaybackSDKReady = () => resolve();
    const script = document.createElement('script');

    script.src = 'https://sdk.scdn.co/spotify-player.js';
    script.onerror = () => reject(new Error('Spotify SDK failed to load'));
    document.head.appendChild(script);
  });

  return sdkLoadPromise;
}

function connectSpotify(): Promise<void> {
  if (spotifyPlayer)
    return Promise.resolve();

  if (spotifyAttempt)
    return spotifyAttempt;

  spotifyAttempt = openSpotify().finally(() => {
    spotifyAttempt = null;
  });

  return spotifyAttempt;
}

async function openSpotify(): Promise<void> {
  if (spotifyPlayer) return; // already connected

  const generation: number = spotifyGeneration;

  spotifyStatus.value = 'connecting';

  const firstToken = await fetchPlaybackToken();

  if (generation !== spotifyGeneration) return;

  if (!firstToken) return; // fetchPlaybackToken already set spotifyStatus ('blocked' | 'error')

  try {
    await loadSpotifySdk();
  } catch {
    spotifyStatus.value = 'error';

    return;
  }

  if (generation !== spotifyGeneration) return;

  const Spotify: SpotifyNamespace | undefined = overlayWindow.Spotify;

  if (!Spotify) {
    spotifyStatus.value = 'error';

    return;
  }

  const widgetName: string = NomNomz.widget.name;
  const player: SpotifyPlayer = new Spotify.Player({
    name: widgetName
      ? `NomNomzBot — ${widgetName}`
      : 'NomNomzBot Overlay',
    getOAuthToken: (cb: (token: string) => void) => {
      fetchPlaybackToken().then((token) => {
        if (token) {
          cb(token);
        }
      });
    },
    volume: spotifyLevel(),
  });

  player.addListener('ready', () => {
    spotifyStatus.value = 'active';

    checkAutoplayAllowed().then((allowed) => {
      if (!allowed) {
        spotifyStatus.value = 'muted';
      }
    });
  });

  player.addListener('not_ready', () => {
    spotifyStatus.value = 'connecting';
  });

  player.addListener('initialization_error', ({ message }) => {
    console.error('[music] initialization_error:', message);
    spotifyStatus.value = 'error';
  });

  player.addListener('authentication_error', ({ message }) => {
    console.error('[music] authentication_error:', message);
    spotifyStatus.value = 'blocked';
  });

  player.addListener('account_error', ({ message }) => {
    console.error('[music] account_error (non-Premium?):', message);
    spotifyStatus.value = 'blocked';
  }); // non-Premium account

  player.addListener('playback_error', ({ message }) => {
    console.error('[music] playback_error:', message);
  });

  const connected = await player.connect();

  if (generation !== spotifyGeneration) {
    player.disconnect();

    return;
  }

  if (!connected) {
    console.error(
      '[music] player.connect() returned false — the SDK refused without firing an error ' +
      'listener. Common cause: this page is not a secure context (EME/DRM audio requires https:// or ' +
      'localhost) — check the widget source URL scheme in OBS.',
    );

    spotifyStatus.value = 'error';
  }

  spotifyPlayer = player;
}

function disconnectSpotify(): void {
  spotifyGeneration++;

  spotifyPlayer?.disconnect();
  spotifyPlayer = null;
  spotifyStatus.value = '';
}

// Chromium suspends a page's audio graph without a user gesture; the SDK still connects and streams
// (network/DRM succeed) but nothing is audible. Probes via a throwaway AudioContext rather than the SDK's
// own (sandboxed in a cross-origin iframe, unreadable). Also covers YouTube's iframe autoplay block.
async function checkAutoplayAllowed(): Promise<boolean> {
  const Ctx = overlayWindow.AudioContext || overlayWindow.webkitAudioContext;

  if (!Ctx)
    return true;

  const ctx = new Ctx();

  await ctx.resume().catch(() => {});
  const allowed = ctx.state === 'running';

  ctx.close().catch(() => {});

  return allowed;
}

function enableAudio(): void {
  checkAutoplayAllowed().then((allowed) => {
    if (allowed) {
      spotifyStatus.value = 'active';
    }
  });

  if (!settings.muted) {
    ytPlayer?.unMute();
  }
}

// The event carries `provider`; the seed read (NomNomz.data.nowPlaying) returns the music.nowPlaying shape,
// which names the same value `engine`.
function onAudioNowPlaying(song: { provider?: string | null; engine?: string } | null): void {
  trackProvider.value = song?.provider || song?.engine || '';

  if (trackProvider.value === 'spotify' && settings.enableAudio) {
    connectSpotify();
  }
}

/** When this fails, the next poll or event tries again. */
function refreshNowPlaying(): void {
  NomNomz.data.nowPlaying().then(onAudioNowPlaying).catch(() => {});
}

function applySettings(): void {
  applyLevel();

  if (settings.enableAudio && trackProvider.value === 'spotify') {
    connectSpotify();
  } else if (!settings.enableAudio) {
    disconnectSpotify();
  }
}

// The SDK re-applies the settings on every (re)join, just before it tells the bot this page is ready. A video
// that kept playing through a bot restart is reported right then, so the bot sees a busy player before it hands
// the next request over, and leaves the song alone instead of reloading it.
function onSettingsOrRejoin(): void {
  applySettings();
  reportYouTubeHeartbeat();
}

onMounted(() => {
  NomNomz.onSettings(onSettingsOrRejoin);
  NomNomz.on('now_playing', onAudioNowPlaying);
  refreshNowPlaying();
  musicPoll = window.setInterval(refreshNowPlaying, 5000);
  NomNomz.on('youtube.seek', onYouTubeSeek);
  NomNomz.on('youtube.volume', onYouTubeVolume);
  NomNomz.on('youtube.stop', onYouTubeStop);
  NomNomz.on('youtube.resume', onYouTubeResume);
  NomNomz.on('youtube.pause', onYouTubePause);
  NomNomz.on('youtube.play', onYouTubePlay);
  ytHeartbeat = window.setInterval(reportYouTubeHeartbeat, YT_HEARTBEAT_MS);
});

onUnmounted(() => {
  NomNomz.off('youtube.seek', onYouTubeSeek);
  NomNomz.off('youtube.volume', onYouTubeVolume);
  NomNomz.off('youtube.stop', onYouTubeStop);
  NomNomz.off('youtube.resume', onYouTubeResume);
  NomNomz.off('youtube.pause', onYouTubePause);
  NomNomz.off('youtube.play', onYouTubePlay);
  NomNomz.off('now_playing', onAudioNowPlaying);

  if (musicPoll) {
    window.clearInterval(musicPoll);
  }

  stopYouTubeFade();

  if (ytHeartbeat) {
    window.clearInterval(ytHeartbeat);
  }

  clearYouTubeEnding();
  disconnectSpotify();
});
</script>

<template>
  <div class="nnz-page youtube-audio"><div ref="ytMount" /></div>
  <div v-if="settings.showIndicator" class="music-indicator">
    <span class="dot" />
  </div>
  <!-- Spotify Connect device status — quiet while connecting/active (the point is invisible audio, not
       a visual element competing for scene space); only a real problem needs the streamer's attention. -->
  <button
    v-if="settings.enableAudio && spotifyStatus === 'muted'"
    class="nnz-spotify-status nnz-spotify-enable"
    @click="enableAudio"
  >
    Click to enable audio playback
  </button>
  <div v-else-if="settings.enableAudio && spotifyStatus === 'blocked'" class="nnz-spotify-status">
    Reconnect Spotify with streaming permission to enable this device (Integrations page).
  </div>
  <div v-else-if="settings.enableAudio && spotifyStatus === 'error'" class="nnz-spotify-status">
    Couldn't start playback — check Spotify Premium and try reloading this source.
  </div>
</template>

<style scoped>
.youtube-audio { position: fixed; width: 1px; height: 1px; opacity: 0; pointer-events: none; }
.music-indicator {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 100%;
  height: 100%;
}

.dot {
  width: 0.75rem;
  height: 0.75rem;
  border-radius: 50%;
  background: var(--nnz-accent); /* the overlay host resolves the widget's, the channel's or the theme's color */
  opacity: 0.6;
}
.nnz-spotify-status {
  position: fixed;
  left: 1rem;
  bottom: 1rem;
  max-width: 46vw;
  padding: 0.5rem 1rem;
  border-radius: 0.5rem;
  color: #fff;
  font-family: system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif;
  font-size: 0.75rem;
  background: rgba(120, 20, 20, 0.85);
  border: 1px solid #d64545;
}
.nnz-spotify-enable {
  cursor: pointer;
  background: var(--nnz-accent);
  border: 1px solid var(--nnz-accent);
  font: inherit;
}
</style>

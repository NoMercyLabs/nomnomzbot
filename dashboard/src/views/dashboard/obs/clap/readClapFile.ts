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

import { answerWithin } from './answerWithin';
import { findClap, type ClapRefusal } from './findClap';

// unreadableMp4: the container is the common one, so the picture inside it is what the browser cannot show.
export type ClapFileProblem = ClapRefusal | 'unreadable' | 'unreadableMp4';

export type ClapClip = {
  url: string;
  clapSeconds: number;
};

export type ClapFileAnswer = { clip: ClapClip } | { problem: ClapFileProblem };

const sampleRate = 48_000;

export function fileNameOf(path: string): string {
  return path.split(/[\\/]/u).at(-1) ?? path;
}

function withoutExtension(name: string): string {
  return name.replace(/\.[^.]*$/u, '');
}

// OBS can turn a recording into an mp4 next to it (Remux Recordings), and that copy keeps the name.
export function isRecordingAt(path: string, name: string): boolean {
  const recorded = fileNameOf(path);

  return withoutExtension(recorded) === withoutExtension(name);
}

// All channels as one: a microphone may sit in the left channel only.
function mixed(sound: AudioBuffer): Float32Array {
  const channels = Array.from({ length: sound.numberOfChannels }, (_, channel) =>
    sound.getChannelData(channel));

  return new Float32Array(sound.length).map((_, index) =>
    channels.reduce((sum, samples) => sum + (samples[index] ?? 0), 0) / channels.length);
}

async function soundOf(file: File): Promise<Float32Array | null> {
  const context = new OfflineAudioContext(1, 1, sampleRate);
  const bytes = await file.arrayBuffer();

  // The browser refuses a file it cannot decode, or one without sound.
  return context.decodeAudioData(bytes).then(mixed, () => null);
}

// A browser that knows the file but not the kind of picture in it (HEVC) loads it with a width of zero.
function showsPicture(url: string): Promise<boolean> {
  const video = document.createElement('video');

  video.muted = true;
  video.preload = 'auto';

  return new Promise((resolve) => {
    video.addEventListener('loadeddata', () => resolve(video.videoWidth > 0), { once: true });
    video.addEventListener('error', () => resolve(false), { once: true });
    video.src = url;
  });
}

function unreadable(name: string): ClapFileProblem {
  return /\.(?:mp4|m4v|mov)$/iu.test(name)
    ? 'unreadableMp4'
    : 'unreadable';
}

// Finds the clap in the sound of a recording and proves that the browser can show its picture. The file stays on
// this computer. Whoever takes the clip lets go of its url.
export async function readClapFile(file: File): Promise<ClapFileAnswer> {
  const url = URL.createObjectURL(file);
  const reading = answerWithin(soundOf(file));
  const showing = answerWithin(showsPicture(url));
  const [samples, isShown] = await Promise.all([reading, showing]);
  const isReadable = samples !== null && isShown === true;
  const search = isReadable
    ? findClap(samples, sampleRate)
    : null;

  if (search?.found)
    return { clip: { url, clapSeconds: search.seconds } };

  URL.revokeObjectURL(url);

  return { problem: search?.reason ?? unreadable(file.name) };
}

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

type ScreenshotProps = {
  src: string;
  width: string;
  height: string;
  alt: string;
  caption: string;
  phone?: string;
  phoneWidth?: string;
  phoneHeight?: string;
};

/** A picture of a dashboard page. A narrow screen gets the phone version, and a click opens the full size. */
export function Screenshot({ src, width, height, alt, caption, phone, phoneWidth, phoneHeight }: ScreenshotProps) {
  return (
    <figure className="not-prose my-8">
      {/* The frame is 1rem round with 0.375rem of padding, so the picture inside is 0.625rem round. */}
      <a
        href={src}
        className="mx-auto block w-fit rounded-2xl bg-zinc-900/5 p-1.5 ring-1 ring-zinc-900/10 dark:bg-white/5 dark:ring-white/10"
      >
        <picture>
          {phone && <source media="(max-width: 639px)" srcSet={phone} width={phoneWidth} height={phoneHeight} />}
          <img
            src={src}
            width={width}
            height={height}
            alt={alt}
            loading="lazy"
            decoding="async"
            className="h-auto max-w-full rounded-[0.625rem]"
          />
        </picture>
      </a>
      <figcaption className="mt-3 text-center text-sm text-zinc-600 dark:text-zinc-400">{caption}</figcaption>
    </figure>
  );
}

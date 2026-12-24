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

type PictureProps = {
  src: string;
  width: string;
  height: string;
  alt: string;
  phone?: string;
  phoneWidth?: string;
  phoneHeight?: string;
  className: string;
};

type ScreenshotProps = Omit<PictureProps, 'className'> & {
  id: string;
  caption: string;
  full: string;
  fullWidth: string;
  fullHeight: string;
  fullPhone?: string;
  fullPhoneWidth?: string;
  fullPhoneHeight?: string;
};

/** One picture, with its own file for a phone when there is one. */
function Picture({ src, width, height, alt, phone, phoneWidth, phoneHeight, className }: PictureProps) {
  return (
    <picture>
      {phone && <source media="(max-width: 639px)" srcSet={phone} width={phoneWidth} height={phoneHeight} />}
      <img src={src} width={width} height={height} alt={alt} loading="lazy" decoding="async" className={className} />
    </picture>
  );
}

/** The part of a dashboard page the text is about. A click opens the full screen over the page. */
export function Screenshot(props: ScreenshotProps) {
  const { id, caption, full, fullWidth, fullHeight, fullPhone, fullPhoneWidth, fullPhoneHeight, ...crop } = props;
  // The browser opens, closes and dismisses a popover by itself. React 18 does not know these attributes yet.
  const opens = { popovertarget: id };
  const closes = { popovertarget: id, popovertargetaction: 'hide' };
  const popover = { popover: 'auto' };

  return (
    <figure className="not-prose my-8">
      {/* The frame is 1rem round with 0.375rem of padding, so the picture inside is 0.625rem round. */}
      <button
        type="button"
        {...opens}
        className="group mx-auto block w-fit max-w-full cursor-zoom-in rounded-2xl bg-zinc-900/5 p-1.5 text-left ring-1 ring-zinc-900/10 dark:bg-white/5 dark:ring-white/10"
      >
        <Picture {...crop} className="h-auto max-w-full rounded-[0.625rem]" />
        <span className="block px-2 pt-2 pb-1 text-xs text-zinc-600 group-hover:text-zinc-900 dark:text-zinc-400 dark:group-hover:text-white">
          Show the full screen
        </span>
      </button>
      <figcaption className="mt-3 text-center text-sm text-zinc-600 dark:text-zinc-400">{caption}</figcaption>

      <div
        id={id}
        {...popover}
        role="dialog"
        aria-label="The full screen"
        className="fixed inset-0 m-auto h-fit max-h-[96dvh] w-fit max-w-[96vw] overflow-auto overscroll-contain rounded-2xl bg-white p-1.5 ring-1 ring-zinc-900/10 backdrop:bg-zinc-900/70 dark:bg-zinc-900 dark:ring-white/10"
      >
        <div className="sticky top-0 left-0 z-10 flex justify-end bg-white pb-1.5 dark:bg-zinc-900">
          <button
            type="button"
            {...closes}
            autoFocus
            className="min-h-11 rounded-[0.625rem] px-4 text-sm font-medium text-zinc-900 hover:bg-zinc-900/5 dark:text-white dark:hover:bg-white/10"
          >
            Close
          </button>
        </div>
        {/* A wide screen without a phone version scrolls sideways on a phone, so its words stay readable. */}
        <Picture
          src={full}
          width={fullWidth}
          height={fullHeight}
          alt={crop.alt}
          phone={fullPhone}
          phoneWidth={fullPhoneWidth}
          phoneHeight={fullPhoneHeight}
          className={`h-auto max-w-full rounded-[0.625rem] ${fullPhone ? '' : 'max-sm:w-[56rem] max-sm:max-w-none'}`}
        />
      </div>
    </figure>
  );
}

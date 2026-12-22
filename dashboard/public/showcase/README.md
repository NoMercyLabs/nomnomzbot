# Showcase pictures

The pictures on the home page: 9 areas, each as a `hero` (with the sidebar), a `group` (without) and a
`page` (the page alone). The commands area has 4 more `page` pictures, one per sample command.
Each is a webp photograph of the real dashboard page filled with the sample channel `crumb_tv`.
A `hero` and a `group` are 1920x1080.

To take them again, start the dev server (`npm run dev`) and run, in `dashboard/`:

```bash
node scripts/capture-showcase.mjs <dev server address> [output folder] [area ...]
```

Without an output folder the pictures land here. Name one or more areas to take only those.

## Feature pictures

`features/<key>.webp` holds one picture per feature of the features page: the dashboard page that runs
the feature, as the live frame of the features page first shows it, 1640x1025. `features/<key>.phone.webp`
is the same page in the frame of a narrow screen, 390x700 (`SHOWCASE_PHONE_ONLY=1` takes only these). A
feature that lives in a dialog has one picture, of the dialog at its own size. The page per feature is listed in
`src/views/site/features/components/featurePages.ts`.

```bash
node scripts/capture-showcase.mjs <dev server address> public/showcase features
node scripts/capture-showcase.mjs <dev server address> public/showcase feature-<key>
```

The run writes the sizes to `src/views/site/features/components/featurePictures.json`. A feature that is
not in that file shows an overlay on the features page, not a picture. Raise `PICTURES` in
`FeatureStage.vue` after a run, so no browser keeps an old picture.

Do not edit a source file while a run is busy: the dev server reloads the page and the picture is lost.

The sample answers live in `src/views/site/home/preview/replies`.

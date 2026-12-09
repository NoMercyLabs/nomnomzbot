# Showcase pictures

The 18 pictures on the home page: 9 areas, each as a `hero` (with the sidebar) and a `group` (without).
Each is a 1920x1080 webp photograph of the real dashboard page filled with the sample channel `crumb_tv`.

To take them again, start the dev server (`npm run dev`) and run, in `dashboard/`:

```bash
node scripts/capture-showcase.mjs <dev server address> [output folder] [area ...]
```

Without an output folder the pictures land here. Name one or more areas to take only those.

The sample answers live in `src/views/site/home/preview/replies`.

<!--
-----------------------------------------------------------------------------
 Copyright (c) NoMercy Labs.

 This file is part of NomNomzBot. You may use, change and share it for free,
 for any noncommercial purpose, under the PolyForm Noncommercial License
 1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
 See LICENSE for details, and TRADEMARKS.md for the name and logo.

 SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-----------------------------------------------------------------------------
-->

# NomNomzBot Steps — Stream Deck plugin

One key, **Run any step**: pick a pipeline step, fill in its form, and a press runs it.
The list holds only the steps the streamer allows for this Stream Deck.

There is no release yet, and no release workflow.

## Development

```bash
cd tools/streamdeck && npm ci   # once, from the workspace root
npm run build -w steps
npm run check -w steps          # type check and tests
```

The names of steps and fields come from `dashboard/src/i18n/schema/en.json` at build time.
A step that is newer than the plugin gets a name made from its key.

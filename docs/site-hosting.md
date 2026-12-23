# Site hosting

The live bot serves `nomnomz.bot`, behind Cloudflare. `https://nomnomz.bot/health/version` names the
commit it runs.

## Two home pages

- **Signed out:** the static page in `server/src/NomNomzBot.Api/Assets/landing/`. It has no script, so it
  shows at once. `Program.cs` sends it when the request has no `nnz_session` cookie.
- **In the dashboard app:** `dashboard/src/views/site/home/`.

Both use the pictures in `dashboard/public/showcase/`. Change the text of both in the same commit.
Take the pictures again with `dashboard/scripts/capture-showcase.mjs`
([how](../dashboard/public/showcase/README.md)).

## The documentation at docs.nomnomz.bot

GitHub Pages serves `docs-site/`. `.github/workflows/pages.yml` builds and publishes it on each push to
`master` that changes `docs-site/**`. A documentation change needs no bot deploy.
How to write and build it: [docs-site/README.md](../docs-site/README.md).

## A static copy of the site

`cd dashboard && npm run build-site` builds the site without a bot behind it, for a local look. Open
`dist-site/` with any static server. Every sign-in button is disabled and its pages make no API call.
Nothing publishes this copy.

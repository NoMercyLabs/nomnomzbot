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

## The GitHub Pages copy

`.github/workflows/pages.yml` also builds a static copy of the site on each push to `master` that changes
`dashboard/**`. No bot runs behind that copy: every sign-in button is disabled (`dashboard/.env.site`)
and its pages make no API call.

Build it locally with `cd dashboard && npm run build-site`, then open `dist-site/` with any static server.

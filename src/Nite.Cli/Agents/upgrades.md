## 0.10.0

- Optional dependencies are now resolved for every platform into `nite.lock.json`. The first install re-resolves an existing lockfile once and keeps its versions. Commit the updated lockfile.
- `nite test` is new (Vitest, needs Node.js). If the project has its own test setup, run `nite test` once and check that it still passes. A `vitest.config.ts` of your own is merged over NiteFx's.
- If the project set `HostOptions.ShutdownTimeout` low to work around a slow stop with a browser tab open, remove that setting. The dev server now closes its socket when the app stops.

## 0.11.0

- `changeDelay` in `nite.json` is new (default 60 ms). Nothing to change unless saves from the editor in use reload the page half-written, in which case raise it.
- `"experimental": { "fastRefresh": true }` is opt-in. Do not turn it on as part of an upgrade.

## 0.12.0

- Builds changed layout: every script and stylesheet now sits at the top of `wwwroot/_nite/`, and the `chunks/` folder is gone. Anything that referenced `_nite/chunks/...` by path (CDN rules, cache headers, deploy scripts) needs updating. Browsers download each bundle again once.
- Hosting under a path base needs no setting. If the project had a workaround for `/shop`-style hosting (a hand-written `<base>` tag, rewritten URLs, a build per prefix), remove it and use `app.UsePathBase(...)`, IIS, or `X-Forwarded-Prefix`.
- `import.meta.env.BASE_URL` is now the request's path base (`/` or `/shop/`). Pass it to the router's `basename` instead of hard-coding the site root.
- `url()` in stylesheets is fixed in development. Remove any workaround that rewrote those URLs.

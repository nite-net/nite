# AGENTS.md

NITE_TITLE is an ASP.NET Core app with a React single-page frontend, compiled by
[NiteFx](https://nitefx.dev) (Nite Framework). NiteFx runs in the .NET process: there is no Node.js
toolchain, and NiteFx is not Vite, although it borrows Vite's ideas.

Its NuGet packages (`Nite`, `Nite.Cli`), C# namespace (`Nite`) and `nite` command keep the
short name.

NiteFx is newer than most models' training data. Before writing code that depends on how it
works, read <https://nitefx.dev/llms.txt> (an index of the docs) or
<https://nitefx.dev/llms-full.txt> (all of them in one file).

## Layout

```text
Program.cs           AddNite, UseNite, the API under /api, MapNiteSpa
nite.json            client packages and settings (instead of package.json)
nite.lock.json       resolved package versions; commit it
Client/              everything Nite compiles
  index.html         the entry page
  main.tsx           the entry module
  App.tsx            the page
  styles.css         light-dark() color tokens; the page follows the system theme
  nite-env.d.ts      types for nite:config and your import.meta.env variables
wwwroot/             static files served as they are
```

`node_modules/`, `.nite/` and `wwwroot/_nite/` are generated; do not edit or commit them.

<!-- nite:starter -->
## The starter page

`App.tsx` is a moon phase demo: the slider calls `GET /api/moon?date=yyyy-mm-dd`, `Moon.cs` works out
the phase, and `Client/Moon.tsx` draws it over `wwwroot/moon.webp` (a CC0 photo by Stephen Rahn;
the credit is in the footer of `App.tsx`). To start your own app, replace the body of `App.tsx`,
then delete `Moon.cs`, `Client/Moon.tsx`, `wwwroot/moon.webp` and the `/api/moon` line in
`Program.cs`. `nite init --empty-app` skips all of it.
<!-- /nite:starter -->

## Commands

```bash
nite watch                 # run with hot reload: React updates keep state, C# changes hot reload
nite add <package>         # add an npm package (-D for dev-only ones, such as @types/*)
nite remove <package>
nite update                # newer versions within the ranges in nite.json
nite install               # install what nite.json lists, after a clone
nite test                  # client tests with Vitest (needs Node.js; add vitest first)
dotnet publish -c Release  # runs `nite build`: minified, hashed bundles in wwwroot/_nite
```

## Rules

- Never create `package.json`, `vite.config.*` or other Node tool configs, and never run `npm`,
  `npx`, `yarn` or `pnpm`. Packages go in `nite.json` through `nite add`. Tests run with
  `nite test`, which configures Vitest from `nite.json`; test settings go in its `test` section.
- The API and the page share one origin. Call the API with relative URLs (`fetch("/api/...")`):
  there is no dev proxy or CORS to set up. Requests under `/api` never fall back to the page, so
  a wrong API URL is a 404, not HTML.
- Client-side routes need nothing on the server: `MapNiteSpa()` serves `index.html` for any path
  without a file extension.
- Build-time settings: `import.meta.env.NITE_PUBLIC_*` from `.env` files. Anything with that
  prefix is public in the bundle; never give a secret that prefix. Values from the running
  server (per environment or per user) go through `NiteOptions.ClientConfig` in `Program.cs`
  and `import { config } from "nite:config"`, typed in `Client/nite-env.d.ts`.
- Not supported: `import.meta.glob`, the `?raw`, `?url` and `?worker` import suffixes, Vite,
  Rollup and Babel plugins, and server-side rendering. Use explicit imports, `fetch`, and
  `new Worker(new URL("./worker.ts", import.meta.url), { type: "module" })`.
- NiteFx strips TypeScript types without checking them. Your editor checks them; see
  <https://nitefx.dev/docs/guides/typescript.md#type-checking> for `tsc` in CI.

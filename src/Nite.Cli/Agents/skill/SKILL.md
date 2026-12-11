---
name: nitefx
description: Build, run, test and deploy apps made with NiteFx (TypeScript and React inside ASP.NET Core, no Node.js). Use when a project has nite.json, a Client folder, or calls AddNite, UseNite or MapNiteSpa.
---

# NiteFx {{version}}

NiteFx runs TypeScript and React inside an ASP.NET Core app. The `nite` command manages
packages and drives the dev loop. There is no Node.js, npm, `package.json` or Vite: do not
create or run any of them.

This skill was written for NiteFx {{version}}. If `nite version` reports something else, run
`nite agents update` to refresh it.

## Commands you will use

| Task | Command |
|---|---|
| Run with hot reload | `nite watch` (Razor islands: `nite watch --browser-refresh`) |
| Add or remove a package | `nite add react-router`, `nite add -D @types/node`, `nite rm name` |
| Install what `nite.json` lists | `nite install` |
| Production build | `dotnet publish -c Release` (runs `nite build` for you) |
| Run client tests | `nite test` |
| Show settings or the cache | `nite config list`, `nite cache dir` |

## Rules

- Packages live in `nite.json` (`dependencies`, `devDependencies`) and `nite.lock.json`.
  Use `nite add` and `nite rm`, never edit `node_modules`. Commit `nite.lock.json`.
- Client code lives in the `clientRoot` folder (default `Client/`). The entry is
  `Client/index.html` with a module script. Files in `wwwroot/` are served as is.
- Server and client share one origin and one process. Call your API with relative URLs such as
  `/api/todos`. No CORS, no dev proxy.
- Nothing type checks at build time (esbuild strips types). Run `tsc --noEmit` against the
  client's tsconfig when you want type errors.
- Environment variables reach client code only if they start with `NITE_PUBLIC_`. Read them with
  `import.meta.env.NITE_PUBLIC_X`. For per-environment or per-request values, use
  `AddNite(options => options.ClientConfig = ...)` and `import { config } from "nite:config"`.
- Do not hard-code the site root. Use `import.meta.env.BASE_URL` (for example as the router
  `basename`), so one build works under any path base.
- Start the app with `nite watch`, not `dotnet run`, so the browser gets hot updates.
  To check Production, `dotnet publish` and run the published output (see hosting).

## Where to read more

Read these only when the task needs them:

- `references/hosting.md`: `Program.cs` wiring, `MapNiteSpa`, path bases, publish and Production.
- `references/testing.md`: `nite test` and Vitest.
- `references/known-issues.md`: problems that come from tools under NiteFx, with workarounds.
- Full documentation: https://nitefx.dev (an `llms.txt` index is at https://nitefx.dev/llms.txt).

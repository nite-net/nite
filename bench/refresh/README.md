# Fast Refresh bench

Decides whether the experimental AST refresh transform (`"experimental": { "fastRefresh": true }`)
is worth keeping. It runs 17 edit scenarios in a real browser against a small NiteFx app and
records what each edit did to a counter the page had counted to 3:

- **kept**: still 3, updated in place.
- **remounted**: back to its initial state, without a page reload.
- **reloaded**: the whole page reloaded.
- **stale**: the edit never showed up (the page broke).

Then it times save-to-screen latency (20 text edits) and reads the dev server's memory.

```bash
node bench/refresh/run.mjs                          # regex (today's default) and ast
node bench/refresh/run.mjs --modes regex,ast,vite   # plus the reference
node bench/refresh/run.mjs --components 300         # a larger module graph
```

Needs the .NET SDK and Playwright with Chromium (`npm i -g playwright && npx playwright install
chromium`). The `vite` mode installs Vite 8 and `@vitejs/plugin-react` 6 into
`bench/refresh/.work/vite`; that pair compiles with Oxc and uses Oxc's port of React's refresh
transform, so it is the reference. Results go to `bench/refresh/results/` (not committed).
Memory is read from `/proc`, so it shows on Linux only.

## Keep/drop bar

Proposed, for the maintainer to adjust:

1. **Correctness.** Never worse than `regex` in any scenario, and state kept in at least 95% of
   the scenarios where the reference keeps it.
2. **Latency.** No more than 10 ms added at the median and 50 ms at the 95th percentile, on the
   300-component app.
3. **Memory.** Dev server memory within 10% of `regex`.

Passing all three is the case for making it the default in a later minor release.

## Results, 3 December 2026

Linux cloud container, Chromium headless, Vite 8.4.1, plugin-react 6.3.1. The 300-component run
gave the same outcomes as the small one.

| Scenario | ideal | regex | ast | vite (Oxc) |
|---|---|---|---|---|
| function component, text edit | kept | kept | kept | kept |
| arrow component, text edit | kept | kept | kept | kept |
| hook added | remounted | remounted | remounted | remounted |
| hook removed | remounted | remounted | remounted | remounted |
| initial state changed | remounted | **kept** | remounted | remounted |
| memo component, text edit | kept | kept | kept | kept |
| forwardRef component, text edit | kept | kept | kept | kept |
| React.memo through a namespace import | kept | kept | kept | kept |
| custom higher-order component, text edit | kept | **remounted** | kept | kept |
| two components in one file, edit the second | kept | kept | kept | kept |
| anonymous default export, text edit | kept | kept | kept | remounted |
| custom hook in the same file changes its hooks | remounted | **reloaded, errors** | remounted | remounted |
| custom hook in another module changes its hooks | remounted | **reloaded, errors** | remounted | **stale, errors** |
| custom hook in another module, text edit | kept | kept | kept | kept |
| non-component export changes | kept | kept | kept | kept |
| class component, text edit | remounted | remounted | remounted | remounted |
| `@refresh reset` comment | remounted | **kept** | remounted | **kept** |

`ast` matches the ideal in all 17. `regex` misses 5. The reference misses 2 (it crashes with
"Rendered more hooks than during the previous render" when a hook in another module changes its
hooks, and ignores `@refresh reset`) and remounts an anonymous default export, which `ast` keeps
because esbuild gives it a name.

| Engine | components | median ms | p95 ms | worst ms | RSS MiB |
|---|---|---|---|---|---|
| regex | 0 | 100 | 100 | 100 | 153 |
| ast | 0 | 100 | 100 | 100 | 156 |
| vite | 0 | 33 | 39 | 39 | 142 |
| regex | 300 | 100 | 101 | 101 | 165 |
| ast | 300 | 100 | 100 | 100 | 161 |
| vite | 300 | 33 | 45 | 45 | 142 |

`ast` adds no measurable latency and its memory is within run-to-run noise of `regex`, so it
passes all three parts of the bar.

## The change delay, 9 December 2026

Most of NiteFx's save-to-screen time is the dev server waiting after the last file change before
compiling (`changeDelay` in nite.json), so that a save written in several steps compiles once.
The bench also writes each save in two steps (half the file, then all of it, 1 to 40 ms apart, 10
saves per gap) and counts reloads, console errors and error overlays shown.

| Delay | median ms | Error overlays flashed (of 10) at gaps of 1–5 / 10 / 20 / 40 ms |
|---|---|---|
| 60 (default) | 100 | 0 / 0 / 0 / 0 |
| 30 | 66 | 0 / 0 / 0 / 10 |
| 15 | 50 | 0 / 0 / 10 / 10 |
| 5 | 33 | 0 / 10 / 10 / 10 |

At every delay the 17 scenarios behave the same, and the overlay always clears itself when the
second write lands. Whenever the gap between writes is longer than the delay, the half file shows
the overlay briefly. 60 ms stays the default; projects whose editors save in one write can lower it.

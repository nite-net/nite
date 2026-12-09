// Fast Refresh bench: runs the edit scenarios in scenarios.mjs against a small NiteFx app with
// each refresh engine, measures save-to-screen latency and dev-server memory, and (with the
// "vite" mode) runs the same scenarios through Vite 8 + @vitejs/plugin-react, whose Oxc-based
// React Refresh transform serves as the reference.
//
//   node bench/refresh/run.mjs [--modes regex,ast,vite] [--components 300] [--iterations 20]
//
// Needs the .NET SDK, and Playwright with Chromium (`npm i -g playwright && npx playwright
// install chromium`). The vite mode also needs Node.js and npm, and downloads Vite.

import { spawn, execFileSync } from "node:child_process";
import { cpSync, existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { scenarios, plain } from "./scenarios.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const require = createRequire(import.meta.url);
const { chromium } = loadPlaywright();

const args = parseArgs(process.argv.slice(2));
const modes = (args.modes ?? "regex,ast").split(",");
const components = Number(args.components ?? 0);
const iterations = Number(args.iterations ?? 20);
const work = join(here, ".work");

const results = {};
const browser = await chromium.launch();
try {
  for (const [index, mode] of modes.entries()) {
    console.log(`\n== ${mode}${components ? ` (${components} extra components)` : ""}`);
    const app = mode === "vite" ? await startVite(5190 + index) : await startNite(mode, 5180 + index);
    try {
      results[mode] = await measure(app);
    } finally {
      await app.stop();
    }
  }
} finally {
  await browser.close();
}

const report = format(results);
console.log("\n" + report);
mkdirSync(join(here, "results"), { recursive: true });
const stamp = new Date().toISOString().replace(/[:.]/g, "-");
writeFileSync(join(here, "results", `${stamp}.json`), JSON.stringify({ components, iterations, results }, null, 2));
writeFileSync(join(here, "results", `${stamp}.md`), report);

async function measure(app) {
  const page = await browser.newPage();
  const outcomes = {};
  for (const scenario of scenarios()) {
    outcomes[scenario.name] = await runScenario(page, app, scenario);
    console.log(`  ${outcomes[scenario.name].outcome.padEnd(10)} ${scenario.name}`);
  }

  // Save-to-screen latency: repeated text edits of a plain component.
  const latencies = [];
  writeFiles(app.client, { "Subject.tsx": plain("v1") });
  await sleep(500);
  await page.goto(app.url);
  await page.waitForSelector("#label");
  for (let i = 2; i < iterations + 2; i++) {
    const started = performance.now();
    writeFiles(app.client, { "Subject.tsx": plain(`v${i}`) });
    await page.waitForFunction((text) => document.querySelector("#label")?.textContent === text, `v${i}`, {
      timeout: 15000,
    });
    latencies.push(performance.now() - started);
    await sleep(100);
  }

  // Editors that save in steps (truncate, then write; or write in chunks): the first write lands
  // a broken half file, the rest follows a little later. A settle wait shorter than that gap
  // compiles the half file; count the errors and reloads it causes.
  const split = await splitWrites(page, app);
  await page.close();

  return { outcomes, latency: summarize(latencies), split, memory: app.memory() };
}

async function splitWrites(page, app) {
  const gaps = [1, 2, 5, 10, 20, 40];
  const result = {};
  for (const gap of gaps) {
    await page.goto(app.url);
    await page.waitForSelector("#label");
    await page.evaluate(() => {
      window.__benchMarker = true;
      window.__overlays = 0;
      new MutationObserver((records) => {
        for (const r of records)
          for (const n of r.addedNodes) if (n.nodeName === "NITE-ERROR-OVERLAY") window.__overlays++;
      }).observe(document.documentElement, { childList: true });
    });
    let errors = 0;
    const onError = (e) => {
      errors++;
      console.log(`    [${gap}ms] pageerror: ${e.message ?? e}`);
    };
    const onConsole = (m) => {
      if (m.type() === "error") {
        errors++;
        console.log(`    [${gap}ms] console: ${m.text()}`);
      }
    };
    page.on("pageerror", onError);
    page.on("console", onConsole);
    let reloads = 0;
    for (let i = 0; i < 10; i++) {
      const text = plain(`s${gap}-${i}`);
      writeFiles(app.client, { "Subject.tsx": text.slice(0, Math.floor(text.length / 2)) });
      await sleep(gap);
      writeFiles(app.client, { "Subject.tsx": text });
      await page.waitForFunction((t) => document.querySelector("#label")?.textContent === t, `s${gap}-${i}`, {
        timeout: 15000,
      });
      await sleep(300);
      const marked = await retry(() => page.evaluate(() => window.__benchMarker === true));
      if (!marked) {
        reloads++;
        await page.evaluate(() => (window.__benchMarker = true));
      }
    }
    page.off("pageerror", onError);
    page.off("console", onConsole);
    const overlays = await page.evaluate(() => window.__overlays ?? 0);
    const stuck = await page.evaluate(() => !!document.querySelector("nite-error-overlay"));
    result[`${gap}ms`] = { reloads, errors, overlays, stuck };
  }
  return result;
}

async function runScenario(page, app, scenario) {
  writeFiles(app.client, scenario.files);
  await sleep(400);
  const loadErrors = [];
  const onLoadError = (message) =>
    typeof message.type !== "function"
      ? loadErrors.push(String(message.message ?? message))
      : message.type() === "error" && loadErrors.push(message.text());
  page.on("console", onLoadError);
  page.on("pageerror", onLoadError);
  await page.goto(app.url);
  try {
    await page.waitForFunction(() => document.querySelector("#label")?.textContent === "v1", null, { timeout: 30000 });
  } catch (error) {
    throw new Error(`"${scenario.name}" did not render: ${loadErrors.join("; ") || error.message}`);
  } finally {
    page.off("console", onLoadError);
    page.off("pageerror", onLoadError);
  }
  for (let i = 0; i < 3; i++) {
    await page.click("#inc");
  }
  await page.waitForFunction(() => document.querySelector("#count")?.textContent === "3");
  await page.evaluate(() => (window.__benchMarker = true));

  const errors = [];
  const onError = (error) => errors.push(String(error.message ?? error));
  const onConsole = (message) => message.type() === "error" && errors.push(message.text());
  page.on("pageerror", onError);
  page.on("console", onConsole);
  const started = performance.now();
  writeFiles(app.client, scenario.edit);

  let updated = true;
  try {
    await page.waitForFunction(() => document.querySelector("#label")?.textContent === "v2", null, { timeout: 10000 });
  } catch {
    updated = false;
  }
  const latency = performance.now() - started;
  await sleep(600); // let a late reload or error surface

  const state = await retry(() =>
    page.evaluate(() => ({
      marker: window.__benchMarker === true,
      count: document.querySelector("#count")?.textContent,
    })),
  );
  page.off("pageerror", onError);
  page.off("console", onConsole);

  const outcome = !updated ? "stale" : !state.marker ? "reloaded" : state.count === "3" ? "kept" : "remounted"; // back to its initial state (0, or whatever the edit made it)
  return { outcome, errors: errors.length, latency: Math.round(latency) };
}

async function startNite(mode, port) {
  const directory = join(work, mode);
  rmSync(directory, { recursive: true, force: true });
  cpSync(join(here, "template"), directory, { recursive: true });
  writeFileSync(
    join(directory, "nite.json"),
    JSON.stringify(
      {
        clientRoot: "Client",
        dependencies: { react: "^19.2.0", "react-dom": "^19.2.0" },
        devDependencies: { "@types/react": "^19.2.0", "@types/react-dom": "^19.2.0" },
        experimental: { fastRefresh: mode === "ast" },
        ...(args["change-delay"] ? { changeDelay: Number(args["change-delay"]) } : {}),
      },
      null,
      2,
    ),
  );
  writeBig(join(directory, "Client"));
  writeFiles(join(directory, "Client"), scenarios()[0].files);

  await ensureFree(port);
  execFileSync("dotnet", ["build", "-v", "q", "-nologo"], { cwd: directory, stdio: "inherit" });
  const child = spawn("dotnet", [join("bin", "Debug", "net10.0", "Bench.dll"), "--urls", `http://127.0.0.1:${port}`], {
    cwd: directory,
    env: { ...process.env, ASPNETCORE_ENVIRONMENT: "Development", DOTNET_WATCH_SUPPRESS_BROWSER_REFRESH: "1" },
    stdio: ["ignore", "pipe", "pipe"],
  });
  child.stdout.on("data", (d) => args.verbose && process.stdout.write(d));
  child.stderr.on("data", (d) => process.stderr.write(d));
  const url = `http://127.0.0.1:${port}/`;
  await waitForServer(url, child);
  return { url, client: join(directory, "Client"), stop: () => stop(child), memory: () => memoryOf(child.pid) };
}

async function startVite(port) {
  const directory = join(work, "vite");
  const client = join(directory, "Client");
  if (!existsSync(join(directory, "node_modules", "vite"))) {
    rmSync(directory, { recursive: true, force: true });
    mkdirSync(directory, { recursive: true });
    writeFileSync(
      join(directory, "package.json"),
      JSON.stringify(
        {
          private: true,
          type: "module",
          devDependencies: {
            vite: "^8.0.0",
            "@vitejs/plugin-react": "^6.0.0",
            react: "^19.2.0",
            "react-dom": "^19.2.0",
          },
        },
        null,
        2,
      ),
    );
    execFileSync("npm", ["install", "--no-audit", "--no-fund", "--loglevel=error"], {
      cwd: directory,
      stdio: "inherit",
    });
  }
  rmSync(client, { recursive: true, force: true });
  cpSync(join(here, "template", "Client"), client, { recursive: true });
  writeBig(client);
  writeFiles(client, scenarios()[0].files);
  writeFileSync(
    join(directory, "vite.config.js"),
    `import react from "@vitejs/plugin-react";\nexport default { root: "Client", plugins: [react()], logLevel: "error" };\n`,
  );

  await ensureFree(port);
  const child = spawn(
    join(directory, "node_modules", ".bin", "vite"),
    ["--port", String(port), "--strictPort", "--host", "127.0.0.1"],
    {
      cwd: directory,
      stdio: ["ignore", "pipe", "pipe"],
    },
  );
  child.stderr.on("data", (d) => process.stderr.write(d));
  const url = `http://127.0.0.1:${port}/`;
  await waitForServer(url, child);
  return { url, client, stop: () => stop(child), memory: () => memoryOf(child.pid) };
}

// A large app: extra components rendered beside the subject, so the module graph is realistic.
function writeBig(client) {
  const files = {};
  const imports = [];
  for (let i = 0; i < components; i++) {
    files[`big/Leaf${i}.tsx`] =
      `import { useState } from "react";\n\nexport function Leaf${i}() {\n  const [n] = useState(${i});\n  return <i hidden>{n}</i>;\n}\n`;
    imports.push(`import { Leaf${i} } from "./big/Leaf${i}";`);
  }
  files["Big.tsx"] =
    `${imports.join("\n")}\n\nexport function Big() {\n  return <>${Array.from({ length: components }, (_, i) => `<Leaf${i} />`).join("")}</>;\n}\n`;
  writeFiles(client, files);
}

function writeFiles(directory, files) {
  for (const [name, text] of Object.entries(files)) {
    const path = join(directory, name);
    mkdirSync(dirname(path), { recursive: true });
    writeFileSync(path, text);
  }
}

// Resident and peak memory of the server process (Linux), in MiB.
function memoryOf(pid) {
  try {
    const status = readFileSync(`/proc/${pid}/status`, "utf8");
    const read = (field) => Number(status.match(new RegExp(`${field}:\\s+(\\d+)`))?.[1] ?? 0) / 1024;
    return { rssMiB: Math.round(read("VmRSS")), peakMiB: Math.round(read("VmHWM")) };
  } catch {
    return null;
  }
}

async function waitForServer(url, child) {
  let exited = false;
  child.once("exit", () => (exited = true));
  for (let attempt = 0; attempt < 240; attempt++) {
    try {
      if ((await fetch(url)).ok) {
        return;
      }
    } catch {
      // not listening yet
    }
    if (exited) {
      throw new Error(`The server for ${url} exited before it answered.`);
    }
    await sleep(500);
  }
  throw new Error(`${url} never answered`);
}

// A server left over from an earlier run would answer in place of the one under test.
async function ensureFree(port) {
  try {
    await fetch(`http://127.0.0.1:${port}/`);
  } catch {
    return;
  }
  throw new Error(`Port ${port} is already in use; stop whatever is listening there first.`);
}

function summarize(values) {
  const sorted = [...values].sort((a, b) => a - b);
  const at = (q) => sorted[Math.min(sorted.length - 1, Math.floor(q * sorted.length))];
  return {
    median: Math.round(at(0.5)),
    p95: Math.round(at(0.95)),
    worst: Math.round(sorted.at(-1)),
    samples: sorted.length,
  };
}

function format(all) {
  const names = Object.keys(all);
  const reference = all.vite ? "vite" : null;
  const lines = [
    `Components beside the subject: ${components}. Latency samples per engine: ${iterations}.`,
    "",
    `| Scenario | ideal | ${names.join(" | ")} |`,
    `|---|---|${names.map(() => "---").join("|")}|`,
  ];
  for (const scenario of scenarios()) {
    const expected = reference ? all[reference].outcomes[scenario.name].outcome : scenario.ideal;
    const cells = names.map((name) => {
      const { outcome, errors } = all[name].outcomes[scenario.name];
      const mark = outcome === expected ? "" : outcome === "kept" || outcome === "remounted" ? " (differs)" : " ✗";
      return `${outcome}${errors ? ` (${errors} errors)` : ""}${mark}`;
    });
    lines.push(`| ${scenario.name} | ${scenario.ideal} | ${cells.join(" | ")} |`);
  }
  lines.push("", "| Engine | median ms | p95 ms | worst ms | RSS MiB | peak MiB |", "|---|---|---|---|---|---|");
  for (const name of names) {
    const { latency, memory } = all[name];
    lines.push(
      `| ${name} | ${latency.median} | ${latency.p95} | ${latency.worst} | ${memory?.rssMiB ?? "?"} | ${memory?.peakMiB ?? "?"} |`,
    );
  }
  const gaps = Object.keys(Object.values(all)[0]?.split ?? {});
  if (gaps.length > 0) {
    lines.push(
      "",
      "Saves written in two steps, 10 per gap (reloads / console errors / error overlays shown):",
      "",
      `| Engine | ${gaps.join(" | ")} |`,
      `|---|${gaps.map(() => "---").join("|")}|`,
    );
    for (const name of names) {
      const split = all[name].split;
      lines.push(
        `| ${name} | ${gaps.map((g) => `${split[g].reloads} / ${split[g].errors} / ${split[g].overlays}${split[g].stuck ? " stuck" : ""}`).join(" | ")} |`,
      );
    }
  }
  return lines.join("\n") + "\n";
}

function loadPlaywright() {
  try {
    return require("playwright");
  } catch {
    const global = execFileSync("npm", ["root", "-g"], { encoding: "utf8" }).trim();
    return require(join(global, "playwright"));
  }
}

function parseArgs(argv) {
  const parsed = {};
  for (let i = 0; i < argv.length; i++) {
    if (argv[i].startsWith("--")) {
      const key = argv[i].slice(2);
      parsed[key] = argv[i + 1]?.startsWith("--") || argv[i + 1] === undefined ? true : argv[++i];
    }
  }
  return parsed;
}

async function retry(action) {
  for (let attempt = 0; ; attempt++) {
    try {
      return await action();
    } catch (error) {
      if (attempt > 20) throw error;
      await sleep(250);
    }
  }
}

function stop(child) {
  return new Promise((resolve) => {
    if (child.exitCode !== null) return resolve();
    child.once("exit", resolve);
    child.kill();
  });
}

function sleep(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

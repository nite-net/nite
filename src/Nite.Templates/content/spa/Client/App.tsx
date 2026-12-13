import { useEffect, useState } from "react";
import { Moon } from "./Moon";

// What GET /api/moon returns; see MoonInfo in Moon.cs.
type MoonInfo = { date: string; phase: string; cycle: number; illumination: number; age: number; nextFull: string };

// yyyy-mm-dd, in the browser's time zone, for a day offset from today.
const isoDay = (offset: number) => {
  const d = new Date();
  d.setDate(d.getDate() + offset);
  return d.toLocaleDateString("sv");
};

function fullMoon({ date, nextFull }: MoonInfo) {
  const days = Math.round((Date.parse(nextFull) - Date.parse(date)) / 86_400_000);
  return days === 0 ? "full moon today" : days === 1 ? "full moon tomorrow" : `full moon in ${days} days`;
}

export function App() {
  const [offset, setOffset] = useState(0);
  const [moon, setMoon] = useState<MoonInfo | null>(null);
  const [error, setError] = useState<string | null>(null);
  const day = isoDay(offset);

  useEffect(() => {
    const abort = new AbortController();
    const load = () =>
      fetch(`/api/moon?date=${day}`, { signal: abort.signal })
        .then((r) => (r.ok ? r.json() : Promise.reject(new Error(`The API answered ${r.status}`))))
        .then((m: MoonInfo) => {
          setMoon(m);
          setError(null);
        })
        .catch((e: Error) => e.name !== "AbortError" && setError(e.message));
    load();
    // Under `nite watch`, C# hot reloads raise this event: ask again, keep state.
    addEventListener("nite:server-update", load);
    return () => {
      abort.abort();
      removeEventListener("nite:server-update", load);
    };
  }, [day]);

  return (
    <main>
      <header>
        <span className="brand">
          <Crescent /> NiteFx
        </span>
        <a href="https://nitefx.dev/docs">Docs</a>
      </header>

      <div>
        <h1>NITE_TITLE</h1>
        <p className="lede">Tonight's moon, worked out by ASP.NET Core and drawn by React.</p>
      </div>

      <div className="panel">
        <div className="row moonrow">
          {moon && <Moon cycle={moon.cycle} />}
          <div>
            <div className="phase">{error ?? moon?.phase ?? "Asking the server…"}</div>
            {moon && (
              <div className="muted-line">
                {Math.round(moon.illumination * 100)}% lit · day {moon.age.toFixed(1)} · {fullMoon(moon)}
              </div>
            )}
          </div>
        </div>
        <div className="row">
          <label className="grow" htmlFor="day">
            <span className="label">
              {new Date(`${day}T12:00`).toLocaleDateString(undefined, { weekday: "long", day: "numeric", month: "long" })}
              {offset === 0 && " (today)"}
            </span>
            <input id="day" type="range" min={-15} max={15} value={offset} onChange={(e) => setOffset(+e.target.value)} />
          </label>
          <button onClick={() => setOffset(0)}>Today</button>
        </div>
        <div className="row status">
          <span className="label">GET /api/moon?date={day}</span>
          {!error && <span className="live">Live</span>}
        </div>
      </div>

      <div>
        <h2>Try it</h2>
        <ol>
          <li>
            <span>1</span>
            <span>Drag the slider. Each move calls the API, and the moon is drawn from the reply.</span>
          </li>
          <li>
            <span>2</span>
            <span>
              Rename a phase in <code>Moon.cs</code> and save. C# hot reloads and the page keeps your date.
            </span>
          </li>
          <li>
            <span>3</span>
            <span>
              Edit <code>Client/Moon.tsx</code>. React updates in place.
            </span>
          </li>
        </ol>
      </div>

      <footer>
        <p>Remove this page when you are ready. The phase is approximate, within about a day.</p>
        <p>
          <a href="https://stocksnap.io/photo/moon-planet-Z6ETWLE1A2">Photo</a> by{" "}
          <a href="https://stocksnap.io/author/srahn">Stephen Rahn</a> <PublicDomain />
        </p>
      </footer>
    </main>
  );
}

function Crescent() {
  return (
    <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
      <path d="M20.5 14.2A8.5 8.5 0 0 1 9.8 3.5a8.5 8.5 0 1 0 10.7 10.7Z" />
    </svg>
  );
}

// The Creative Commons and CC0 marks from Tabler Icons (MIT, https://tabler.io/icons), (c) Paweł Kuna.
function PublicDomain() {
  const icon = {
    width: 16,
    height: 16,
    viewBox: "0 0 24 24",
    fill: "none",
    stroke: "currentColor",
    strokeWidth: 2,
    strokeLinecap: "round",
    strokeLinejoin: "round",
    "aria-hidden": true,
  } as const;
  return (
    <span className="cc" role="img" aria-label="Public domain, CC0">
      <svg {...icon}>
        <path d="M3 12a9 9 0 1 0 18 0a9 9 0 1 0 -18 0" />
        <path d="M10.5 10.5c-.847 -.71 -2.132 -.658 -2.914 .116a1.928 1.928 0 0 0 0 2.768c.782 .774 2.067 .825 2.914 .116" />
        <path d="M16.5 10.5c-.847 -.71 -2.132 -.658 -2.914 .116a1.928 1.928 0 0 0 0 2.768c.782 .774 2.067 .825 2.914 .116" />
      </svg>
      <svg {...icon}>
        <path d="M3 12a9 9 0 1 0 18 0a9 9 0 1 0 -18 0" />
        <path d="M9 12a3 4 0 1 0 6 0a3 4 0 1 0 -6 0" />
        <path d="M14 9l-4 6" />
      </svg>
    </span>
  );
}

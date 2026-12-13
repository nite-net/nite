import { useEffect, useState } from "react";
import { MoonDisc } from "../MoonDisc";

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

// `initial` is today's moon, worked out by Index.cshtml on the server, so the first paint needs no request.
export default function Moon({ initial }: { initial: MoonInfo }) {
  const [offset, setOffset] = useState(0);
  const [moon, setMoon] = useState<MoonInfo>(initial);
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
    return () => abort.abort();
  }, [day]);

  return (
    <div className="panel">
      <div className="row moonrow">
        <MoonDisc cycle={moon.cycle} />
        <div>
          <div className="phase">{error ?? moon.phase}</div>
          <div className="muted-line">
            {Math.round(moon.illumination * 100)}% lit · day {moon.age.toFixed(1)} · {fullMoon(moon)}
          </div>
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
  );
}

import { lazy, Suspense } from "react";
import { NavLink, Route, Routes } from "react-router";
import { config } from "nite:config";
import { Dashboard } from "./routes/Dashboard";

// A separate chunk, fetched by a relative URL from the main bundle.
const Orders = lazy(() => import("./routes/Orders"));

export function App() {
  return (
    <div className="shell">
      <header className="topbar">
        <span className="brand">Admin</span>
        <nav>
          <NavLink to="/" end>Dashboard</NavLink>
          <NavLink to="/orders">Orders</NavLink>
        </nav>
        {config.otherApp && <a className="other" href={config.otherApp.url}>{config.otherApp.name} →</a>}
      </header>
      <main>
        <Suspense fallback={<p className="muted">Loading…</p>}>
          <Routes>
            <Route path="/" element={<Dashboard />} />
            <Route path="/orders" element={<Orders />} />
            <Route path="*" element={<p className="muted">Nothing here.</p>} />
          </Routes>
        </Suspense>
        <p className="muted small">Served under <code>{import.meta.env.BASE_URL}</code></p>
      </main>
    </div>
  );
}

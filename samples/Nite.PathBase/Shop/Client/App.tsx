import { lazy, Suspense } from "react";
import { NavLink, Route, Routes } from "react-router";
import { config } from "nite:config";
import { Products } from "./routes/Products";

// Loaded only when someone opens the cart: a separate chunk, fetched by a relative URL from the
// main bundle, so it is found under /shop/_nite/ without the bundle knowing about /shop.
const Cart = lazy(() => import("./routes/Cart"));

export function App() {
  return (
    <div className="shell">
      <header className="topbar">
        <span className="brand">Shop</span>
        <nav>
          <NavLink to="/" end>Products</NavLink>
          <NavLink to="/cart">Cart</NavLink>
        </nav>
        {config.otherApp && <a className="other" href={config.otherApp.url}>{config.otherApp.name} →</a>}
      </header>
      <main>
        <Suspense fallback={<p className="muted">Loading…</p>}>
          <Routes>
            <Route path="/" element={<Products />} />
            <Route path="/cart" element={<Cart />} />
            <Route path="*" element={<p className="muted">Nothing here.</p>} />
          </Routes>
        </Suspense>
        <p className="muted small">Served under <code>{import.meta.env.BASE_URL}</code></p>
      </main>
    </div>
  );
}

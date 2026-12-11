import { useEffect, useState } from "react";
import { get } from "../api";
import type { Order } from "./Orders";

export function Dashboard() {
  const [orders, setOrders] = useState<Order[]>();
  const [error, setError] = useState<string>();

  useEffect(() => {
    get<Order[]>("orders").then(setOrders, e => setError(String(e)));
  }, []);

  if (error) return <p className="error">{error}</p>;
  if (!orders) return <p className="muted">Loading…</p>;
  const total = orders.reduce((sum, o) => sum + o.total, 0);
  return (
    <section className="card">
      <h1>Dashboard</h1>
      <p>{orders.length} orders, ${total.toFixed(2)} in total.</p>
    </section>
  );
}

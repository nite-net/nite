import { useEffect, useState } from "react";
import { get } from "../api";

export type Order = { id: number; customer: string; total: number; status: string };

export default function Orders() {
  const [orders, setOrders] = useState<Order[]>();

  useEffect(() => {
    get<Order[]>("orders").then(setOrders);
  }, []);

  return (
    <section className="card">
      <h1>Orders</h1>
      <table>
        <tbody>
          {orders?.map(o => (
            <tr key={o.id}>
              <td>#{o.id}</td>
              <td>{o.customer}</td>
              <td>${o.total.toFixed(2)}</td>
              <td className="muted">{o.status}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}

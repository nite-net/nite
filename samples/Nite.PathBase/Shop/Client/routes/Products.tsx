import { useEffect, useState } from "react";
import { get } from "../api";
import book from "../images/book.svg";
import tag from "../images/tag.svg";
import hat from "../images/hat.svg";

type Product = { id: number; name: string; image: string; price: number };

// Imported images are URLs. In a production build each is resolved from the bundle's own
// location, so it points under /shop/_nite/assets/ behind the gateway and /_nite/assets/ without it.
const images: Record<string, string> = { book, tag, hat };

export function Products() {
  const [products, setProducts] = useState<Product[]>();
  const [error, setError] = useState<string>();

  useEffect(() => {
    get<Product[]>("products").then(setProducts, e => setError(String(e)));
  }, []);

  if (error) return <p className="error">{error}</p>;
  if (!products) return <p className="muted">Loading…</p>;
  return (
    <ul className="grid">
      {products.map(p => (
        <li key={p.id} className="card product">
          <img src={images[p.image]} alt="" width={64} height={64} />
          <strong>{p.name}</strong>
          <span className="muted">${p.price.toFixed(2)}</span>
        </li>
      ))}
    </ul>
  );
}

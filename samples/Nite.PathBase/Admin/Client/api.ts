// The API is this app's own, so its URLs go under the same path base as the page. A root-relative
// "/api/..." would reach the gateway's root instead, which is no app at all.
export async function get<T>(path: string): Promise<T> {
  const url = `${import.meta.env.BASE_URL}api/${path}`;
  const response = await fetch(url);
  if (!response.ok) throw new Error(`GET ${url} failed: ${response.status}`);
  return response.json() as Promise<T>;
}

import Subject from "./Subject";
import { Big } from "./Big";

// A refresh boundary between main.tsx and the subject, so a subject that is not a boundary
// itself propagates here instead of reloading the page.
export function App() {
  return (
    <>
      <Subject />
      <Big />
    </>
  );
}

// cycle: 0 is new, 0.25 first quarter, 0.5 full, 0.75 last quarter.
// A photo of the full moon, with the part the sun does not reach shaded over it.
export function MoonDisc({ cycle }: { cycle: number }) {
  const waning = cycle > 0.5;
  const t = Math.cos(2 * Math.PI * (waning ? 1 - cycle : cycle));
  const rx = 50 * Math.abs(t); // width of the terminator ellipse
  const lit = `M60 10 A50 50 0 0 1 60 110 A${rx} 50 0 0 ${t > 0 ? 0 : 1} 60 10Z`;

  return (
    <svg viewBox="0 0 120 120" role="img" aria-label="Moon">
      <defs>
        <clipPath id="disc">
          <circle cx="60" cy="60" r="50" />
        </clipPath>
        <filter id="soft" x="-10%" y="-10%" width="120%" height="120%">
          <feGaussianBlur stdDeviation="1.4" />
        </filter>
        <mask id="shade">
          <rect width="120" height="120" fill="#fff" />
          <path d={lit} fill="#000" filter="url(#soft)" transform={waning ? "translate(120 0) scale(-1 1)" : undefined} />
        </mask>
      </defs>
      <g clipPath="url(#disc)">
        <image href="/moon.webp" x="10" y="10" width="100" height="100" />
        <rect width="120" height="120" fill="var(--moon-shade)" fillOpacity=".92" mask="url(#shade)" />
      </g>
      <circle cx="60" cy="60" r="50" fill="none" stroke="var(--moon-ring)" />
    </svg>
  );
}

import { useEffect, useRef, useState } from "react";
import { downloadsOf, type Release } from "../hooks/useReleases";
import { useStarCount } from "../hooks/useStarCount";
import { language, t } from "../i18n";

const whole = (count: number) => Math.round(count).toLocaleString(language);

/** Counts up to a number the first time it is seen. */
function Count({ to }: { to: number }) {
  const ref = useRef<HTMLSpanElement>(null);
  const [part, setPart] = useState(() => (matchMedia("(prefers-reduced-motion: reduce)").matches ? 1 : 0));

  useEffect(() => {
    let frame = 0;
    const watcher = new IntersectionObserver(([entry]) => {
      if (!entry.isIntersecting) return;
      watcher.disconnect();
      const start = performance.now();
      const run = (now: number) => {
        const done = Math.min(1, Math.max(0, now - start) / 1400);
        setPart((before) => Math.max(before, 1 - (1 - done) ** 4));
        if (done < 1) frame = requestAnimationFrame(run);
      };
      frame = requestAnimationFrame(run);
    });
    watcher.observe(ref.current!);
    return () => { watcher.disconnect(); cancelAnimationFrame(frame); };
  }, []);

  // The whole number keeps its room, and is what a screen reader says.
  return (
    <span ref={ref} className={part < 1 ? "count counting" : "count"}>
      <span>{whole(to)}</span>
      <span aria-hidden="true">{whole(to * part)}</span>
    </span>
  );
}

/** Downloads and stars, live from GitHub. There is nothing to show before there are any. */
export default function Numbers({ releases }: { releases: Release[] }) {
  const stars = useStarCount(), downloads = downloadsOf(releases);
  if (!stars && !downloads) return null;
  return (
    <dl className="numbers">
      {downloads > 0 && <div><dt>{t("nav.downloads")}</dt><dd><Count to={downloads} /></dd></div>}
      {stars > 0 && <div><dt>{t("about.stars")}</dt><dd><Count to={stars} /></dd></div>}
    </dl>
  );
}

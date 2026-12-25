import { useEffect, useRef, useState } from "react";
import { speeds, type Speed } from "../data/speed";
import { language, t } from "../i18n";
import { Count } from "./Numbers";
import Where from "./Where";

/** The panes of a lane that light up. */
const PANES = 24;
const number = (n: number, digits: number) => n.toLocaleString(language, { minimumFractionDigits: digits, maximumFractionDigits: digits });
/** A time as people say it, always with the unit and the digits of the whole one, so that it doesn't jump while it runs. */
const writer = (whole: number) => (ms: number) => (whole < 1000 ? `${number(ms, whole < 10 && whole % 1 ? 1 : 0)} ms` : whole < 60_000 ? `${number(ms / 1000, 1)} s` : `${number(ms / 60_000, 1)} min`);

/** Nobody sees 20 ms, and nobody waits for 3 minutes. Then it runs at another pace, and says so. */
const paceOf = (longest: number) => (longest > 10_000 ? 10 ** Math.ceil(Math.log10(longest / 10_000)) : longest < 500 ? 1 / 10 ** Math.ceil(Math.log10(500 / longest)) : 1);
const paceText = (pace: number) => t(pace > 1 ? "speed.faster" : "speed.slower", { n: Math.round(pace > 1 ? pace : 1 / pace).toLocaleString(language) });

const Pace = ({ pace }: { pace: number }) => (pace === 1 ? null : <p className="pace">{paceText(pace)}</p>);
const From = ({ speed }: { speed: Speed }) => <Where>{speed.how} <a href={speed.source} target="_blank" rel="noopener noreferrer">{t("speed.repeat")}</a></Where>;

/** Plays measured times against each other, as long as they really took. Without motion it shows how it ends. */
function Race({ speed }: { speed: Speed }) {
  const longest = Math.max(...speed.runs.map((run) => run.ms)), pace = paceOf(longest);
  const lanes = useRef<HTMLDListElement>(null);
  const [still] = useState(() => matchMedia("(prefers-reduced-motion: reduce)").matches);
  const [round, setRound] = useState(0);
  const [now, setNow] = useState(still ? longest : 0);

  useEffect(() => {
    if (still) return;
    let frame = 0, start = 0;
    const run = (time: number) => {
      start ||= time;
      const at = Math.min(longest, (time - start) * pace);
      setNow(at);
      if (at < longest) frame = requestAnimationFrame(run);
    };
    const watcher = new IntersectionObserver(([entry]) => {
      if (!entry.isIntersecting) return;
      watcher.disconnect();
      frame = requestAnimationFrame(run);
    }, { threshold: 0.35 });
    watcher.observe(lanes.current!);
    return () => { watcher.disconnect(); cancelAnimationFrame(frame); };
  }, [still, round, longest, pace]);

  return (
    <figure className="race on-color">
      <figcaption>{speed.what}</figcaption>
      <dl ref={lanes}>
        {speed.runs.map(({ name, ms }, lane) => {
          const write = writer(ms), at = Math.min(now, ms), lit = Math.floor((at / ms) * PANES);
          return (
            <div key={name} className={lane ? undefined : "ours"}>
              <dt>{name}</dt>
              <dd>
                <span className="lane" aria-hidden="true">{Array.from({ length: PANES }, (_, i) => <i key={i} className={i < lit ? "lit" : undefined} />)}</span>
                <b><span className="only-heard">{write(ms)}</span><span aria-hidden="true">{write(at)}</span></b>
              </dd>
            </div>
          );
        })}
      </dl>
      <Pace pace={pace} />
      <div className="race-end">
        {!still && <button type="button" className="button" disabled={now < longest} onClick={() => { setNow(0); setRound(round + 1); }}>{t("speed.again")}</button>}
        <From speed={speed} />
      </div>
    </figure>
  );
}

/** One time alone: it counts up to it, for as long as it really took. */
function Counter({ speed }: { speed: Speed }) {
  const [{ ms }] = speed.runs, pace = paceOf(ms);
  return (
    <div className="counter">
      <p className="time"><Count to={ms} takes={ms / pace} write={writer(ms)} even /></p>
      <h3>{speed.what}</h3>
      <Pace pace={pace} />
      <From speed={speed} />
    </div>
  );
}

/** Measured times, from data/speed.ts. Without any there is nothing here. */
export default function Speeds() {
  if (!speeds.length) return null;
  const races = speeds.filter((speed) => speed.runs.length > 1), alone = speeds.filter((speed) => speed.runs.length === 1);
  return (
    <section id="speed" className="wrap section">
      <h2>{t("speed.t")}</h2>
      {races.length > 0 && <div className="races">{races.map((speed) => <Race key={speed.what} speed={speed} />)}</div>}
      {alone.length > 0 && <div className="counters">{alone.map((speed) => <Counter key={speed.what} speed={speed} />)}</div>}
    </section>
  );
}

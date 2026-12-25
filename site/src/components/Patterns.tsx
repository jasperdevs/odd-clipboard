import { useEffect, useRef, useState, type CSSProperties, type ReactNode } from "react";
import { LOGO } from "./Logo";
import { PatternsButton, usePatternsMove } from "./Playback";
import { t } from "../i18n";

/**
 * Pictures made from the logo. Each one shows what its place on the page is about, with what OddClipboard does: copies land
 * on a pile, and the one you want slides out and comes to the top. They move while they can be seen.
 */
function Moving({ name, ground, children }: { name: string; ground?: string; children: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null);
  const [seen, setSeen] = useState(false);
  const moves = usePatternsMove();
  useEffect(() => {
    const watcher = new IntersectionObserver(([entry]) => setSeen(entry.isIntersecting));
    watcher.observe(ref.current!);
    return () => watcher.disconnect();
  }, []);
  return <div ref={ref} className={`moving ${name} ${seen && moves ? "" : "resting"}`} style={{ background: ground }} aria-hidden="true">{children}</div>;
}

const SOLID = "var(--brand-solid)", DARK = "var(--brand-dark)", LIGHT = "var(--brand-light)", PALE = "var(--brand-pale)", SOFT = "var(--brand-soft)", FAINT = "var(--brand-faint)";
const WHITE = "var(--brand-white)", INK = "var(--brand-ink)", DETAIL = "var(--brand-detail)";
const range = (n: number) => Array.from({ length: n }, (_, i) => i);
const wait = (seconds: number) => ({ animationDelay: `${seconds}s` }) as CSSProperties;

type Moves = { className?: string; style?: CSSProperties };

/** The logo around a point, this wide. What moves goes in the group, so it turns around that point. */
function Mark({ x, y, size, fill = WHITE, className, style }: { x: number; y: number; size: number; fill?: string } & Moves) {
  return (
    <g transform={`translate(${x} ${y})`}>
      <g className={className} style={style}>
        <g transform={`scale(${size / 420}) translate(-256 -256)`}>
          <path d={LOGO} fill={fill} fillRule="evenodd" />
        </g>
      </g>
    </g>
  );
}

/** A copy: a sheet with the logo on it, or an empty one. */
function Sheet({ x, y, w, fill = WHITE, logo, turn = 0, className, style }: { x: number; y: number; w: number; fill?: string; logo?: string; turn?: number } & Moves) {
  return (
    <g transform={`translate(${x} ${y}) rotate(${turn})`}>
      <g className={className} style={style}>
        <rect x={-w / 2} y={w * -0.6} width={w} height={w * 1.2} rx={w * 0.17} fill={fill} />
        {logo && <Mark x={0} y={0} size={w * 0.74} fill={logo} />}
      </g>
    </g>
  );
}

/** Three sheets. The one at the bottom slides out and comes to the top. */
const Pile = ({ x, y, w, late = 0, found = WHITE, logo = SOLID, colors = [LIGHT, PALE, SOFT] }: { x: number; y: number; w: number; late?: number; found?: string; logo?: string; colors?: string[] }) => {
  const style = { ...wait(late), "--out": `${w * 0.72}px`, "--up": `${w * -1.7}px` } as CSSProperties;
  return (
    <>
      <Sheet x={x - w * 0.07} y={y + w * 0.09} w={w} turn={-7} fill={found} logo={logo} className="pull under" style={style} />
      <Sheet x={x - w * 0.05} y={y + w * 0.08} w={w} turn={-9} fill={colors[0]} />
      <Sheet x={x + w * 0.05} y={y + w * 0.02} w={w} turn={6} fill={colors[1]} />
      <Sheet x={x} y={y} w={w} turn={-2} fill={colors[2]} />
      <Sheet x={x} y={y} w={w} fill={found} logo={logo} className="pull over" style={style} />
    </>
  );
};

const Panel = ({ children }: { children: ReactNode }) => (
  <svg viewBox="0 0 420 185" preserveAspectRatio="xMidYMid slice"><path fill={SOLID} d="M0 0h420v185H0z" />{children}</svg>
);

const Large = () => <i><svg viewBox="46 46 420 420"><path d={LOGO} fill="currentColor" fillRule="evenodd" /></svg></i>;

/** A large, faint logo that runs from one part of the home page into the next, behind everything. Now and then it is lifted and put back. */
export const BigLogo = ({ at }: { at: "start" | "into-features" | "into-comparison" | "into-about" }) => <Moving name={`big-logo ${at}`}><Large /></Moving>;

/** The same on the other pages, cut off by an edge. */
export const Backdrop = ({ of }: { of: "low" | "left" | "high" }) => <Moving name={`backdrop ${of}`}><Large /></Moving>;

/** On the first screen and the last one: two large logos, which feel it when a copy lands. */
export const Bursts = () => <div className={`bursts ${usePatternsMove() ? "" : "resting"}`} aria-hidden="true"><Large /><Large /></div>;

/**
 * Logos come along one at a time, and on each lands a copy. Only transforms and opacity move, so that all of it starts over
 * in the same frame, which cannot be seen.
 */
export function StackLine() {
  const middle = 17, burst = <svg viewBox="44 50 424 412"><path d={LOGO} fill="currentColor" fillRule="evenodd" /></svg>;
  return (
    <div className="strip">
      <Moving name="strip-line">
        <div className="line">
          {range(middle * 2 + 2).map((i) => (
            <span key={i}>{burst}{i <= middle + 1 && <><i className={i <= middle ? "copy" : "copy next"} /><i className={i <= middle ? "copy top" : "copy top next"}>{burst}</i></>}</span>
          ))}
        </div>
      </Moving>
      <PatternsButton />
    </div>
  );
}

/** About the name: rows of the same sheet, until one is taken away. The logo lands in its place, and the others make room. */
export function OddOneOut() {
  const odd = { x: 4, y: 1 };
  const plain = { x: "-19", y: "-23", width: "38", height: "46", rx: "8", fill: PALE };
  return (
    <div className="odd-one">
      <Moving name="odd-picture">
        <svg viewBox="0 0 616 352">
          <path fill={SOLID} d="M0 0h616v352H0z" />
          {range(7).flatMap((i) => range(4).map((j) => {
            const dx = i - odd.x, dy = j - odd.y, far = Math.hypot(dx, dy), push = 21 / far ** 1.4;
            const style = { "--x": `${(dx / far) * push}px`, "--y": `${(dy / far) * push}px`, "--turn": `${(dx * 9) / far ** 1.4}deg` } as CSSProperties;
            return far > 0 && <g key={`${i} ${j}`} transform={`translate(${i * 84 + 56} ${j * 84 + 50})`}><rect className="pushed" style={style} {...plain} /></g>;
          }))}
          <g transform={`translate(${odd.x * 84 + 56} ${odd.y * 84 + 50})`}><rect className="was-plain" {...plain} /></g>
          <Mark x={odd.x * 84 + 56} y={odd.y * 84 + 50} size={104} className="is-odd" />
        </svg>
      </Moving>
      <PatternsButton />
    </div>
  );
}

/** Features: piles, and out of one after another comes what you want. */
const Piles = () => <Panel>{range(5).flatMap((i) => range(2).map((j) => <Pile key={`${i} ${j}`} x={i * 86 + 38} y={j * 92 + 48} w={46} late={((i * 3 + j * 5) % 10) * -0.6} />))}</Panel>;

/** Compare: the same sheets in rows, and one that comes out from under them. */
const Different = () => (
  <Panel>
    {range(9).flatMap((i) => range(3).map((j) => !(i === 5 && j === 1) && <Sheet key={`${i} ${j}`} x={i * 50 + 10} y={j * 62 + 30} w={34} fill={(i + j) % 2 ? LIGHT : PALE} />))}
    <Pile x={260} y={92} w={58} />
  </Panel>
);

/** Downloads: logos land on each other, row by row, like a progress bar. */
const Filling = () => <Panel>{range(9).flatMap((i) => range(4).map((j) => <Mark key={`${i} ${j}`} x={i * 46 + 26} y={j * 44 + 26} size={36} fill={(i + j) % 3 ? SOFT : WHITE} className="land" style={wait((3 - j) * 0.55 + i * 0.06)} />))}</Panel>;

const HEART = [".xxx.xxx.", "xxxxxxxxx", "xxxxxxxxx", ".xxxxxxx.", "..xxxxx..", "...xxx...", "....x...."];

/** Donate: a heart that is put together from the bottom up. */
const Heart = () => (
  <Panel>
    {range(17).flatMap((i) => HEART.map((row, j) => {
      const inside = row[i - 4] === "x", x = i * 25 + 10, y = j * 25 + 18;
      return inside
        ? <Mark key={`${i} ${j}`} x={x} y={y} size={23} className="land" style={wait((6 - j) * 0.28 + Math.abs(i - 8) * 0.04)} />
        : <Mark key={`${i} ${j}`} x={x} y={y} size={11} fill={LIGHT} />;
    }))}
  </Panel>
);

/** Privacy: on some copies lands a black sheet. */
const Covering = () => (
  <Panel>
    {range(8).flatMap((i) => range(3).map((j) => <Sheet key={`${i} ${j}`} x={i * 54 + 22} y={j * 62 + 30} w={38} fill={(i + j) % 3 ? SOFT : WHITE} logo={SOLID} />))}
    {[[1, 0], [6, 0], [3, 1], [4, 1], [0, 2], [5, 2], [7, 1]].map(([i, j], n) => <Sheet key={n} x={i * 54 + 22} y={j * 62 + 30} w={43} turn={n % 2 ? 4 : -4} fill={INK} className="land" style={wait(n * 0.3)} />)}
  </Panel>
);

/** A page that is not there: one sheet after another is lifted, and nothing is under it. */
const Looking = () => (
  <Panel>
    {range(7).flatMap((i) => range(2).map((j) => {
      const x = i * 60 + 30, y = j * 88 + 48;
      return i === 4 && j === 0
        ? <rect key="gone" x={x - 20} y={y - 24} width="40" height="48" rx="7" fill="none" stroke={SOFT} strokeWidth="3" strokeDasharray="7 7" />
        : <g key={`${i} ${j}`}><Sheet x={x} y={y} w={42} fill={DARK} /><Sheet x={x} y={y} w={42} fill={(i + j) % 2 ? PALE : SOFT} logo={SOLID} className="lift" style={wait((j * 7 + i) * 0.4)} /></g>;
    }))}
  </Panel>
);

const headers = { features: Piles, compare: Different, downloads: Filling, donate: Heart, privacy: Covering, missing: Looking };
export type HeaderPattern = keyof typeof headers;
export function HeaderPicture({ of }: { of: HeaderPattern }) {
  const Picture = headers[of];
  return <div className="header-picture"><Moving name="whole"><Picture /></Moving><PatternsButton /></div>;
}

const stroke = (color: string, width = 5) => ({ fill: "none", stroke: color, strokeWidth: width, strokeLinecap: "round", strokeLinejoin: "round" }) as const;
const words = { fontWeight: 700, textAnchor: "middle", dominantBaseline: "central" } as const;

/** What each question is about, in the same order: [background, picture]. */
const tiles: [string, ReactNode][] = [
  [SOLID, <><Sheet x={30} y={58} w={34} turn={-8} fill={PALE} className="land" /><Sheet x={70} y={58} w={34} turn={8} fill={SOFT} className="land" style={wait(0.3)} /><Sheet x={50} y={48} w={42} logo={SOLID} className="land" style={wait(0.6)} /></>],
  [FAINT, <><Mark x={50} y={70} size={40} fill={SOLID} />{[14, 25, 36].map((r, i) => <path key={r} className="vanish" style={wait(-i * 0.15)} d={`M${50 - r} ${52 - r * 0.45}A${r * 1.25} ${r * 1.25} 0 0 1 ${50 + r} ${52 - r * 0.45}`} {...stroke(SOLID)} />)}<path className="slash" pathLength={1} d="M22 14 78 86" {...stroke(DETAIL, 6)} /></>],
  [DARK, <><rect x="17" y="24" width="66" height="62" rx="12" fill={PALE} /><g className="press"><rect x="17" y="14" width="66" height="62" rx="12" fill={WHITE} /><Mark x={50} y={45} size={44} fill={SOLID} /></g></>],
  [LIGHT, <><Sheet x={46} y={54} w={48} turn={-8} fill={SOFT} /><Sheet x={50} y={50} w={48} logo={SOLID} className="land" style={wait(-1)} /></>],
  [FAINT, <><Mark x={50} y={50} size={76} fill={SOLID} /><rect className="land" x="8" y="36" width="84" height="28" rx="6" fill={INK} /></>],
  [LIGHT, <><path d="M16 34v46h68V34H50l-7-9H16z" fill={DARK} /><Mark x={50} y={44} size={42} className="drop-in" /><path d="M14 52h72l-5 32H19z" fill={FAINT} /></>],
  [WHITE, <><rect x="12" y="18" width="60" height="50" rx="9" fill={SOLID} /><path d="m18 62 16-20 11 12 9-9 13 17z" fill={SOFT} /><circle cx="58" cy="32" r="6" fill={FAINT} /><g className="land" style={wait(-2)}><rect x="42" y="40" width="46" height="46" rx="9" fill={DARK} /><text x="65" y="64" fontSize="32" fill={WHITE} {...words}>T</text></g></>],
  [SOLID, <><Mark x={50} y={38} size={42} className="out-of" /><path d="M24 50h52l-5 38H29z" fill={FAINT} /><path d="M42 60v18M58 60v18" {...stroke(SOLID)} /></>],
  [DARK, <><rect x="6" y="28" width="40" height="32" rx="4" fill={WHITE} /><rect x="54" y="28" width="40" height="32" rx="4" fill={WHITE} /><path d="M26 60v12m-9 0h18M74 60v12m-9 0h18" {...stroke(WHITE, 4)} /><Mark x={26} y={44} size={26} fill={SOLID} /><Mark x={74} y={44} size={26} fill={PALE} /></>],
  [WHITE, <><g className="around"><path d="M50 12a38 38 0 0 1 38 38M50 88a38 38 0 0 1-38-38" {...stroke(SOLID, 6)} /><path d="m78 42 10 10 9-11M22 58 12 48 3 59" {...stroke(SOLID, 6)} /></g><Mark x={50} y={50} size={40} fill={SOLID} /></>],
  [SOLID, <>{range(9).map((i) => i !== 4 && <rect key={i} x={13 + (i % 3) * 29} y={11 + Math.floor(i / 3) * 29} width="16" height="20" rx="3" fill={PALE} />)}<Mark x={50} y={50} size={42} className="land" /></>],
  [FAINT, <><path d="M22 16h56a9 9 0 0 1 9 9v38a9 9 0 0 1-9 9H52L34 88V72H22a9 9 0 0 1-9-9V25a9 9 0 0 1 9-9z" fill={SOLID} /><Mark x={50} y={44} size={42} className="hop" /></>],
];

/** What each fact is about. */
const factPictures = {
  fast: [DARK, <>{[26, 50, 74].map((y, i) => <path key={y} className="vanish" style={wait(i * 0.12)} d={`M8 ${y}h${22 - (i % 2) * 8}`} {...stroke(PALE, 6)} />)}<Sheet x={62} y={50} w={46} turn={8} logo={SOLID} className="land" /></>],
  free: [SOLID, <g className="heartbeat"><path d="M50 87C22 68 10 53 10 36a21 21 0 0 1 40-9 21 21 0 0 1 40 9c0 17-12 32-40 51z" fill={WHITE} /><Mark x={50} y={47} size={40} fill={SOLID} /></g>],
  open: [FAINT, <><path d="M27 26 9 50l18 24M73 26l18 24-18 24" {...stroke(DARK, 8)} /><Mark x={50} y={50} size={42} fill={SOLID} className="land" /></>],
  modern: [LIGHT, <><path d="M50 18H20a8 8 0 0 0-8 8v48a8 8 0 0 0 8 8h30z" fill={WHITE} /><path d="M50 18h30a8 8 0 0 1 8 8v48a8 8 0 0 1-8 8H50z" fill={INK} /><Mark x={50} y={50} size={42} fill={PALE} className="hop" /></>],
  stays: [DARK, <><rect x="10" y="17" width="80" height="54" rx="7" fill={WHITE} /><path d="M50 72v12m-17 0h34" {...stroke(WHITE, 6)} /><Mark x={50} y={44} size={42} fill={SOLID} className="stay-in" /></>],
  account: [FAINT, <><circle cx="50" cy="36" r="17" fill={SOLID} /><path d="M18 86a32 27 0 0 1 64 0z" fill={SOLID} /><path className="slash" pathLength={1} d="M18 16 82 88" {...stroke(INK, 7)} /></>],
  portable: [LIGHT, <g className="plug-in"><path d="M36 10h28v22H36z" fill={FAINT} /><path d="M43 17h5v7h-5zM52 17h5v7h-5z" fill={LIGHT} /><rect x="26" y="32" width="48" height="58" rx="9" fill={WHITE} /><Mark x={50} y={61} size={34} fill={SOLID} /></g>],
} satisfies Record<string, [string, ReactNode]>;
export type Fact = keyof typeof factPictures;

export const FactPicture = ({ of }: { of: Fact }) => {
  const [color, picture] = factPictures[of];
  return <Moving name="fact-picture" ground={color as string}><svg viewBox="0 0 100 100">{picture}</svg></Moving>;
};

/** Next to the questions: a tile for each, which opens it. The questions themselves do the same for a keyboard. */
export function QuestionTiles({ open, choose }: { open: number; choose: (question: number) => void }) {
  return (
    <div className="tiles-place">
      <Moving name="tiles">
        {tiles.map(([color, picture], i) => (
          <button key={i} type="button" tabIndex={-1} title={t(`q.${i + 1}.q` as Parameters<typeof t>[0])} className={`${open === i + 1 ? "current" : ""} ${color === WHITE ? "light" : ""}`} style={{ background: color }} onClick={() => choose(i + 1)}>
            <svg viewBox="0 0 100 100">{picture}</svg>
          </button>
        ))}
      </Moving>
      <PatternsButton />
    </div>
  );
}

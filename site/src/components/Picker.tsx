import { useEffect, useRef, type KeyboardEvent, type ReactNode } from "react";
import { filters, isIn, matches, snippets, type Copy, type Filter, type Kind } from "../data/demo";
import { here } from "../data/systems";
import { t, type Key } from "../i18n";

const Line = ({ children }: { children: ReactNode }) => (
  <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">{children}</svg>
);
const pictures: Record<Filter, ReactNode> = {
  all: <Line><path d="M8 6h12M8 12h12M8 18h12M4 6h.01M4 12h.01M4 18h.01" /></Line>,
  text: <Line><path d="m3 15 4.500-11L12 15M4.600 11h5.800M12.500 20l4.300-10.500L21 20M14 16.500h5.500" /></Line>,
  link: <Line><path d="M10 7H7.500a5 5 0 0 0 0 10H10M14 7h2.500a5 5 0 0 1 0 10H14M8 12h8" /></Line>,
  picture: <Line><rect x="4" y="4" width="16" height="16" rx="2.500" /><path d="m5 19 7-7 7 7" /><circle cx="15.500" cy="8.500" r="1.300" /></Line>,
  files: <Line><path d="M3 18V6.500A1.500 1.500 0 0 1 4.500 5h4l2.500 2.500h8.500A1.500 1.500 0 0 1 21 9v9a1.500 1.500 0 0 1-1.500 1.500h-15A1.500 1.500 0 0 1 3 18zM3 10h18" /></Line>,
  color: <Line><path d="M12 3.500c5 0 9 3.400 9 7.800 0 3-2 4.700-4.500 4.700-2.400 0-3.500.6-3.500 2 0 1.300-.6 2.500-2 2.500-4.500 0-8-3.800-8-8.500a8.600 8.600 0 0 1 9-8.500z" /><path d="M8 9h.01M12 7.500h.01M16 9h.01M7 13h.01" strokeWidth="2.200" /></Line>,
  pinned: <Line><path d="m14.500 4 5.500 5.500-2 .8-3.500 3.500-.8 3.700-7.200-7.200 3.700-.8 3.500-3.500zM9.800 14.200 4 20" /></Line>,
  snippet: <Line><path d="M4 6.500A2.500 2.500 0 0 1 6.500 4h11A2.500 2.500 0 0 1 20 6.500V14l-6 6H6.500A2.500 2.500 0 0 1 4 17.500zM20 14h-3.500A2.500 2.500 0 0 0 14 16.500V20" /></Line>,
};

export type State = { copies: Copy[]; query: string; filter: Filter; at: number; marked: number[]; paused: boolean };
export const closed = { query: "", filter: "all", at: 0, marked: [] } as const satisfies Partial<State>;

/** What is in the list now. */
const shownIn = ({ copies, query, filter }: State) => (filter === "snippet" ? snippets : copies).filter((copy) => isIn(copy, filter) && matches(copy, query));

const isKey = (when: string): when is Key => when === "demo.now";

function Row({ copy, n, current, mark, choose }: { copy: Copy; n: number; current: boolean; mark: number; choose: () => void }) {
  return (
    <li id={`copy-${copy.id}`} role="option" aria-selected={current} className={copy.picture ? "with-picture" : undefined} onClick={choose}>
      <span className="tile" style={copy.kind === "color" ? { background: copy.text } : undefined}>
        {copy.picture ? <img src={copy.picture} alt="" /> : copy.kind !== "color" && pictures[copy.kind as Kind]}
        {mark > 0 && <b>{mark}</b>}
      </span>
      <span className="about-copy">
        <span>{copy.title}</span>
        <small>{[isKey(copy.when) ? t(copy.when) : copy.when, copy.from, copy.more].filter(Boolean).join(" · ")}</small>
      </span>
      {copy.pinned && <span className="is-pinned" title={t("demo.pinned")}>{pictures.pinned}</span>}
      {n < 10 && <small className="number" aria-hidden="true">{n}</small>}
    </li>
  );
}

type Props = {
  state: State;
  change: (state: State) => void;
  /** Nobody is using it: it only shows how it works. */
  shows: boolean;
  paste: (copies: Copy[], plain: boolean) => void;
  close: () => void;
};

/** The window of the app, with what it does by keyboard and mouse. */
export default function Picker({ state, change, shows, paste, close }: Props) {
  const list = shownIn(state), at = Math.min(state.at, list.length - 1), current: Copy | undefined = list[at];
  const input = useRef<HTMLInputElement>(null), rows = useRef<HTMLUListElement>(null);
  const set = (some: Partial<State>) => change({ ...state, ...some });

  useEffect(() => {
    if (!shows) input.current!.focus({ preventScroll: true });
  }, [shows]);

  // Only the list scrolls, never the page.
  useEffect(() => {
    const row = rows.current!.children[at] as HTMLElement | undefined, box = rows.current!;
    if (row) box.scrollTop = Math.max(row.offsetTop + row.offsetHeight - box.clientHeight + 6, Math.min(box.scrollTop, row.offsetTop - 6));
  }, [at, state.query, state.filter]);

  const showFilter = (step: number) => {
    const now = filters.findIndex(([name]) => name === state.filter);
    set({ filter: filters[(now + step + filters.length) % filters.length][0], at: 0 });
  };
  const chosen = () => {
    const all = [...state.copies, ...snippets], marked = state.marked.flatMap((id) => all.find((copy) => copy.id === id) ?? []);
    return marked.length ? marked : current ? [current] : [];
  };
  const mark = (id: number) => set({ marked: state.marked.includes(id) ? state.marked.filter((other) => other !== id) : [...state.marked, id] });

  const press = (event: KeyboardEvent) => {
    const { key, shiftKey } = event, control = event.ctrlKey || event.metaKey;
    const onButton = (event.target as HTMLElement).tagName === "BUTTON";
    const digit = /^Digit([1-9])$/.exec(event.code)?.[1];
    if (key === "Escape") close();
    else if (key === "Enter" && !onButton) paste(chosen(), shiftKey);
    else if (key === "ArrowDown") set({ at: Math.min(at + 1, list.length - 1) });
    else if (key === "ArrowUp") set({ at: Math.max(at - 1, 0) });
    else if (key === "ArrowRight" && !state.query) showFilter(1);
    else if (key === "ArrowLeft" && !state.query) showFilter(-1);
    else if (control && digit && list[+digit - 1]) paste([list[+digit - 1]], false);
    else if (control && event.code === "Space" && current) mark(current.id);
    else if (control && key.toLowerCase() === "p" && current && current.kind !== "snippet") set({ copies: state.copies.map((copy) => (copy === current ? { ...copy, pinned: !copy.pinned } : copy)) });
    else if (key === "Delete" && !state.query && current && current.kind !== "snippet") set({ copies: state.copies.filter((copy) => copy !== current), marked: state.marked.filter((id) => id !== current.id) });
    else return;
    event.preventDefault();
  };

  return (
    <div className={`picker ${here === "Windows" ? "fluent" : ""}`} role="dialog" aria-label="OddClipboard" onKeyDown={press}>
      <label className="picker-search">
        <Line><circle cx="10.500" cy="10.500" r="6" /><path d="m15 15 5 5" /></Line>
        <input
          ref={input} type="text" role="combobox" aria-expanded="true" aria-controls="copies" aria-label={t("demo.search")} aria-activedescendant={current && `copy-${current.id}`}
          placeholder={t("demo.search")} value={state.query} autoComplete="off" autoCapitalize="off" spellCheck={false} onChange={(event) => set({ query: event.target.value, at: 0 })}
        />
      </label>
      <div className="picker-kinds" role="group" aria-label={t("s.label")}>
        {filters.map(([name, label]) => (
          <button key={name} type="button" aria-pressed={state.filter === name} aria-label={t(label)} title={t(label)} onClick={() => { set({ filter: name, at: 0 }); input.current!.focus({ preventScroll: true }); }}>{pictures[name]}</button>
        ))}
      </div>
      <ul ref={rows} id="copies" role="listbox" aria-label={t("demo.list")}>
        {list.map((copy, i) => <Row key={copy.id} copy={copy} n={i + 1} current={i === at} mark={state.marked.indexOf(copy.id) + 1} choose={() => paste([copy], false)} />)}
      </ul>
      {!list.length && <p className="nothing">{t("demo.nothing")}</p>}
      <footer>
        <small aria-live="polite">{state.marked.length ? t("demo.marked", { n: state.marked.length }) : state.paused ? t("demo.paused") : list.length === 1 ? t("demo.one") : t("demo.count", { n: list.length })}</small>
        <button type="button" aria-pressed={state.paused} aria-label={t(state.paused ? "demo.resume" : "demo.pause")} title={t(state.paused ? "demo.resume" : "demo.pause")} onClick={() => set({ paused: !state.paused })}>
          <Line>{state.paused ? <path d="M7 5v14l12-7z" /> : <path d="M6.500 5h3v14h-3zM14.500 5h3v14h-3z" />}</Line>
        </button>
        <button type="button" aria-label={t("demo.settings")} title={t("demo.settings")} onClick={() => document.getElementById("yours")?.scrollIntoView({ behavior: "smooth" })}>
          <Line><circle cx="12" cy="12" r="3" /><path d="M10.500 3h3l.5 2.600 1.900.8 2.200-1.500 2.100 2.100-1.500 2.200.8 1.900 2.500.4v3l-2.600.5-.8 1.900 1.500 2.200-2.100 2.100-2.200-1.500-1.900.8-.4 2.500h-3l-.5-2.600-1.900-.8-2.200 1.500-2.100-2.100 1.500-2.200-.8-1.900L2 13.500v-3l2.600-.5.8-1.900-1.500-2.200L6 3.800l2.200 1.500 1.900-.8z" /></Line>
        </button>
      </footer>
    </div>
  );
}

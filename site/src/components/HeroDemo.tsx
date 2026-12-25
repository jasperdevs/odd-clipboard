import { useEffect, useRef, useState, type FocusEvent, type KeyboardEvent, type ReactNode } from "react";
import { copies, scenes, type Copy } from "../data/demo";
import { here, openKeys } from "../data/systems";
import { t } from "../i18n";
import HowTo, { Keys } from "./HowTo";
import { HeroBursts } from "./Patterns";
import Picker, { closed, type State } from "./Picker";
import { PlaybackButton, usePlayback } from "./Playback";

// A page can't have Win+V for itself: that opens the clipboard history of Windows. So this one takes the keys the app has on Linux.
const tryKeys = here === "Mac" ? openKeys : ["Ctrl", "Alt", "V"];
const wantsToOpen = (event: KeyboardEvent) => event.code === "KeyV" && (here === "Mac" ? event.metaKey && event.shiftKey : event.ctrlKey && event.altKey);

const fresh: State = { copies, ...closed, marked: [], paused: false };

/** A copy as it lands in the message. */
function nodesOf(copy: Copy, plain: boolean): Node[] {
  if (copy.picture && !plain) {
    const image = new Image();
    image.src = copy.picture;
    image.alt = copy.title;
    return [image];
  }
  if (copy.html && !plain) return [...document.createRange().createContextualFragment(copy.html).childNodes];
  const text = copy.text.replace("{date}", new Date().toLocaleDateString("en-US", { month: "long", day: "numeric", year: "numeric" }));
  return [document.createTextNode(text)];
}

/** Where the text cursor is, in the stage. An empty line has no place of its own, so something is put there for a moment. */
function placeOf(range: Range, stage: HTMLElement) {
  const box = stage.getBoundingClientRect();
  let place = [...range.getClientRects()].pop();
  if (!place) {
    const mark = document.createElement("span");
    mark.textContent = "\u200b";
    range.cloneRange().insertNode(mark);
    place = mark.getBoundingClientRect();
    const parent = mark.parentNode!;
    mark.remove();
    parent.normalize();
  }
  return { x: place.left - box.left, y: place.top - box.top, h: place.height };
}

/** What it is, and the app at work below. It plays by itself until someone uses it. It never reads the real clipboard. */
export default function HeroDemo({ children }: { children: ReactNode }) {
  const { playing, toggle } = usePlayback();
  const [used, setUsed] = useState(false);
  const [state, setState] = useState(fresh);
  const [place, setPlace] = useState<{ left: number; top: number; width: number; height: number }>();
  const [pressed, setPressed] = useState<string[]>();
  const stage = useRef<HTMLDivElement>(null), editor = useRef<HTMLDivElement>(null), caret = useRef<HTMLElement>(null);
  /** Where the text cursor was when the window opened. */
  const back = useRef<Range>(null);
  const plays = playing && !used;

  const openAt = (range: Range) => {
    const box = stage.current!, { x, y, h } = placeOf(range, box);
    const width = Math.min(360, box.clientWidth - 24);
    // Below the line, or above it if there is more room. It is never over it.
    const above = y - 20, below = box.clientHeight - y - h - 20, height = Math.min(430, Math.max(above, below));
    setPlace({ left: Math.max(12, Math.min(x, box.clientWidth - width - 12)), top: height <= below ? y + h + 8 : y - height - 8, width, height });
  };

  /** Puts the cursor of the show at the end of the message. */
  const showCaret = () => {
    const mark = caret.current ?? document.createElement("i");
    mark.className = "fake-caret";
    caret.current = mark;
    editor.current!.append(mark);
    const range = document.createRange();
    range.selectNode(mark);
    return range;
  };

  useEffect(() => {
    if (used) return;
    const text = editor.current!;
    let gone = false, seen = true;
    const watcher = new IntersectionObserver(([entry]) => { seen = entry.isIntersecting; });
    watcher.observe(text);
    const wait = async (ms: number) => {
      do await new Promise((done) => setTimeout(done, ms)); while (!seen && !gone);
      if (gone) throw new Error("stopped");
    };
    const start = () => {
      text.replaceChildren();
      setState(fresh);
      setPlace(undefined);
      setPressed(undefined);
      return showCaret();
    };

    // Without motion it is one picture: the window is open, and something was found.
    if (!playing) {
      if (!text.childNodes.length) {
        start();
        caret.current!.before(scenes[0].write);
        openAt(showCaret());
        setState({ ...fresh, query: scenes[0].search });
      }
      return () => watcher.disconnect();
    }

    const play = async () => {
      for (;;) {
        start();
        await wait(900);
        for (const { write, search, id } of scenes) {
          for (const letter of write) {
            caret.current!.before(letter);
            await wait(26);
          }
          text.normalize();
          await wait(450);
          setPressed(openKeys);
          await wait(420);
          openAt(showCaret());
          await wait(700);
          setPressed(undefined);
          for (let i = 1; i <= search.length; i++) {
            setState({ ...fresh, query: search.slice(0, i) });
            await wait(130);
          }
          await wait(1100);
          setPressed(["Enter"]);
          await wait(380);
          setPlace(undefined);
          setState(fresh);
          caret.current!.before(...nodesOf(copies.find((copy) => copy.id === id)!, false), document.createElement("br"));
          await wait(700);
          setPressed(undefined);
          await wait(900);
        }
        await wait(3200);
      }
    };
    play().catch((error: Error) => { if (!gone) throw error; });
    return () => { gone = true; watcher.disconnect(); };
  }, [playing, used]);

  /** Someone wants to use it, so the show is over, and goes on from where it was. */
  const take = () => {
    if (used || !caret.current) return;
    const range = document.createRange();
    range.setStartBefore(caret.current);
    range.collapse(true);
    caret.current.remove();
    caret.current = null;
    back.current = range;
    setPressed(undefined);
    setUsed(true);
  };

  const inEditor = () => {
    const selection = getSelection();
    const range = selection?.rangeCount ? selection.getRangeAt(0) : undefined;
    return range && editor.current!.contains(range.startContainer) ? range.cloneRange() : undefined;
  };
  const atEnd = () => {
    const range = document.createRange();
    range.selectNodeContents(editor.current!);
    range.collapse(false);
    return range;
  };
  const goBack = (range = back.current ?? atEnd()) => {
    editor.current!.focus({ preventScroll: true });
    const selection = getSelection()!;
    selection.removeAllRanges();
    selection.addRange(range);
  };

  /** By keyboard, the text cursor goes to where the show had it. A click has its own place. */
  const focus = (event: FocusEvent) => {
    const first = !!caret.current;
    take();
    if (first && event.target === editor.current) goBack();
  };

  const open = () => {
    take();
    const range = inEditor() ?? (back.current && editor.current!.contains(back.current.startContainer) ? back.current : atEnd());
    back.current = range;
    setState((now) => ({ ...now, ...closed, marked: [] }));
    openAt(range);
  };
  const close = () => {
    setPlace(undefined);
    goBack();
  };
  const paste = (chosen: Copy[], plain: boolean) => {
    if (!chosen.length) return;
    take();
    const range = back.current ?? atEnd();
    range.deleteContents();
    const all = document.createDocumentFragment();
    chosen.forEach((copy, i) => all.append(...(i ? [document.createElement("br")] : []), ...nodesOf(copy, plain)));
    const last = all.lastChild!;
    range.insertNode(all);
    range.setStartAfter(last);
    range.collapse(true);
    setPlace(undefined);
    // What was pasted is on top the next time, like in the app.
    const ids = chosen.map((copy) => copy.id);
    setState((now) => ({ ...now, ...closed, marked: [], copies: [...now.copies.filter((copy) => ids.includes(copy.id)), ...now.copies.filter((copy) => !ids.includes(copy.id))] }));
    goBack(range);
  };

  const remember = () => {
    const text = getSelection()?.toString().trim();
    if (!text || state.paused) return;
    setState((now) => ({ ...now, copies: [{ id: Date.now(), kind: "text", title: text.replace(/\s+/g, " "), text, when: "demo.now", from: t("demo.here") }, ...now.copies.filter((copy) => copy.text !== text)] }));
  };

  return (
    <section className={`desktop ${playing ? "" : "paused"}`}>
      <div className="desktop-scene selected">
        <HeroBursts />
        <div className="desktop-text on-blue">{children}</div>
        <div className="desktop-screen">
          <div className="picture hero-picture">
            <div ref={stage} className="stage" role="group" aria-label={t("demo.name")} onPointerDown={take} onFocus={focus} onKeyDown={(event) => { if (wantsToOpen(event)) { event.preventDefault(); if (place) close(); else open(); } }}>
              <svg className="wallpaper" viewBox="0 0 1200 800" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
                <path fill="#1b44d2" d="M0 0h1200v800H0z" /><path fill="#5b7cf2" d="M0 330C230 170 420 430 660 330S1010 40 1200 120V800H0z" /><path fill="#1b44d2" d="M0 470C240 330 470 590 720 480S1050 240 1200 300V800H0z" /><path fill="#0b2fb8" d="M0 640C260 500 520 760 780 640S1090 470 1200 500V800H0z" />
              </svg>
              <div className="letter">
                <header>{t("demo.message")}{pressed && plays && <span aria-hidden="true"><Keys keys={pressed} /></span>}</header>
                <div
                  ref={editor} className="letter-text" contentEditable suppressContentEditableWarning role="textbox" aria-multiline="true" aria-label={t("demo.write")} spellCheck={false}
                  onPointerDown={() => setPlace(undefined)}
                  onCopy={remember} onCut={remember}
                  onPaste={(event) => { event.preventDefault(); back.current = inEditor() ?? atEnd(); paste(state.copies.slice(0, 1), false); }}
                  onDrop={(event) => event.preventDefault()}
                />
                <footer><button type="button" aria-expanded={!!place} onPointerDown={(event) => event.preventDefault()} onClick={() => (place && used ? close() : open())}>{t("demo.open")}<Keys keys={tryKeys} /></button></footer>
              </div>
              {place && <div className="picker-place" style={place}><Picker state={state} change={setState} shows={!used} paste={paste} close={close} /></div>}
            </div>
            <PlaybackButton playing={plays} toggle={() => { if (used) { setUsed(false); if (!playing) toggle(); } else toggle(); }} about={t("demo.name")} />
          </div>
        </div>
        <HowTo />
      </div>
    </section>
  );
}

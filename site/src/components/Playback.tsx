import { useState, useSyncExternalStore } from "react";
import { PauseIcon, PlayIcon } from "./Icons";
import { t } from "../i18n";

const still = window.matchMedia("(prefers-reduced-motion: reduce)");

/** Animations play by themselves, except for people who asked their system for less motion. */
export function usePlayback() {
  const [playing, setPlaying] = useState(() => !still.matches);
  return { playing, toggle: () => setPlaying((now) => !now) };
}

export function PlaybackButton({ playing, toggle, about }: { playing: boolean; toggle: () => void; about: string }) {
  const label = t(playing ? "s.pause" : "s.play");
  return (
    <button type="button" className="playback" onClick={toggle} aria-label={`${label}: ${about}`} title={label}>
      {playing ? <PauseIcon /> : <PlayIcon />}
    </button>
  );
}

// The patterns belong together: who stops one wants all of them to stop.
let patternsMove = true;
const watching = new Set<() => void>();
const watch = (tell: () => void) => {
  watching.add(tell);
  return () => { watching.delete(tell); };
};
export const usePatternsMove = () => useSyncExternalStore(watch, () => patternsMove);

/** Stops all patterns, and lets them go on. With less motion they stand still anyway, and then the style sheet hides this. */
export function PatternsButton() {
  const toggle = () => {
    patternsMove = !patternsMove;
    watching.forEach((tell) => tell());
  };
  return <span className="patterns-button"><PlaybackButton playing={usePatternsMove()} toggle={toggle} about={t("s.patterns")} /></span>;
}

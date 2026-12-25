/**
 * A measured time. "what" is what was done, "how" says when, on what computer, with which files, and how often, and "source"
 * is the address where it is written how to repeat it. The first run is OddClipboard. With only that one it is a number that
 * counts up, with others it is a race between them.
 */
export type Speed = { what: string; how: string; source: string; runs: { name: string; ms: number }[] };

const source = "https://github.com/jasperdevs/odd-clipboard/blob/main/docs-internal/SPEED.md";
const on = (processor: string) => `Measured on December 25, 2026, on a computer of GitHub with 4 threads of an AMD EPYC ${processor}, with Windows Server 2025.`;

/** The part "Fast" of the home page. Only measured numbers, the same as between the marks in docs-internal/SPEED.md. */
export const speeds: Speed[] = [
  { what: "Finding “cofee” among 10,000 copies", source, how: `${on("7763")} The middle of 15 searches.`, runs: [{ name: "OddClipboard 0.1.0", ms: 4.6 }] },
  { what: "From the shortcut to the open window", source, how: `${on("9V45")} The middle of 20 times. CopyQ 17 took 31 ms, and Ditto 3.25 took 3 ms.`, runs: [{ name: "OddClipboard 0.1.0", ms: 45 }] },
  { what: "Keeping a screenshot in 4K", source, how: `${on("7763")} The middle of 5 times.`, runs: [{ name: "OddClipboard 0.1.0", ms: 56 }] },
];

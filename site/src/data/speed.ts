/**
 * A measured time. "what" is what was done, "how" says when, on what computer, with which files, and how often, and "source"
 * is the address where it is written how to repeat it. The first run is OddClipboard. With only that one it is a number that
 * counts up, with others it is a race between them.
 */
export type Speed = { what: string; how: string; source: string; runs: { name: string; ms: number }[] };

/**
 * The part "Fast" of the home page. It is not there while this is empty, and then the site does not say "fast" anywhere.
 * Only measured numbers. An example:
 *   {
 *     what: "Searching 10,000 copies", source: "https://github.com/jasperdevs/odd-clipboard/blob/main/docs/speed.md",
 *     how: "Measured on December 24, 2026, on (the computer) with Windows 11. The middle of 5 runs.",
 *     runs: [{ name: "OddClipboard 1.0.0", ms: 8 }, { name: "Other App 3.2", ms: 1400 }],
 *   },
 */
export const speeds: Speed[] = [];

import type { Key } from "../i18n";

export type Kind = "text" | "link" | "picture" | "files" | "color" | "snippet";
export type Filter = "all" | Kind | "pinned";

/** A copy in the demo. "says" is what else search finds, like the words in a picture. */
export type Copy = { id: number; kind: Kind; title: string; from?: string; when: Key | string; more?: string; pinned?: boolean; text: string; html?: string; picture?: string; says?: string };

export const filters: [Filter, Key][] = [
  ["all", "demo.all"], ["text", "demo.text"], ["link", "demo.link"], ["picture", "demo.picture"], ["files", "demo.files"], ["color", "demo.color"], ["pinned", "demo.pinned"], ["snippet", "demo.snippet"],
];

const drawing = (svg: string) => `data:image/svg+xml,${encodeURIComponent(svg)}`;
const mountains = drawing('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 960 540" width="960" height="540"><path fill="#ffd898" d="M0 0h960v540H0z"/><circle cx="780" cy="150" r="72" fill="#fff0c4"/><path fill="#e09a6c" d="m0 380 240-210 220 180 230-120 270 160v150H0z"/><path fill="#8d5862" d="m0 440 220-140 260 170 260-150 220 130v90H0z"/><path fill="#3f3b56" d="m0 480 280-50 240 70 250-90 190 60v70H0z"/></svg>');
const line = (y: number, left: string, right: string, bold = "") => `<text x="190" y="${y}" ${bold}>${left}</text><text x="450" y="${y}" text-anchor="end" ${bold}>${right}</text>`;
const receipt = drawing(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 640 480" width="640" height="480"><path fill="#e8e4da" d="M0 0h640v480H0z"/><path fill="#fff" d="M150 40h340v400H150z"/><g font-family="ui-monospace,Consolas,monospace" font-size="27" fill="#222">${line(110, "Corner Cafe", "", 'font-weight="700"')}${line(190, "2 Coffee", "7.00")}${line(240, "1 Croissant", "2.80")}<path d="M190 275h260" stroke="#222" stroke-width="2"/>${line(325, "Total", "9.80", 'font-weight="700"')}</g></svg>`);

/** The same copies as in the pictures of the app. */
export const copies: Copy[] = [
  { id: 1, kind: "text", title: "See you at half past seven!", when: "demo.now", from: "WhatsApp", text: "See you at half past seven!" },
  { id: 2, kind: "text", title: 'def greet(name): print(f"Hello, {name}!")', when: "1 minute ago", from: "Code", more: "2 lines", text: 'def greet(name):\n    print(f"Hello, {name}!")' },
  { id: 3, kind: "link", title: "https://en.wikipedia.org/wiki/Clipboard_(computing)", when: "4 minutes ago", from: "Chrome", text: "https://en.wikipedia.org/wiki/Clipboard_(computing)" },
  { id: 4, kind: "picture", title: "Picture", when: "12 minutes ago", from: "Chrome", more: "960 × 540", picture: mountains, text: "" },
  { id: 5, kind: "text", title: "Meeting on Thursday at 10:00, room 4. Please bring the plan.", when: "26 minutes ago", from: "Outlook", pinned: true, text: "Meeting on Thursday at 10:00, room 4. Please bring the plan.", html: "Meeting on <b>Thursday at 10:00, room 4</b>. Please bring the plan." },
  { id: 6, kind: "files", title: "Beach.jpg, Harbour.jpg, Market.jpg", when: "48 minutes ago", from: "Explorer", more: "3 files", text: "Beach.jpg, Harbour.jpg, Market.jpg" },
  { id: 7, kind: "color", title: "#0B2FB8", when: "6:03 PM", from: "Figma", more: "Design", pinned: true, text: "#0B2FB8" },
  { id: 8, kind: "picture", title: "Corner Cafe 2 Coffee 7.00 1 Croissant 2.80 Total 9.80", when: "Yesterday 8:02 PM", from: "OddSnap", more: "640 × 480", picture: receipt, text: "Corner Cafe\n2 Coffee 7.00\n1 Croissant 2.80\nTotal 9.80" },
  { id: 9, kind: "text", title: "Lindenstraße 12, 10969 Berlin", when: "Yesterday 5:40 PM", from: "Maps", text: "Lindenstraße 12, 10969 Berlin" },
  { id: 10, kind: "link", title: "https://getoddsnap.com/", when: "Yesterday 4:15 PM", from: "Firefox", text: "https://getoddsnap.com/" },
  { id: 11, kind: "text", title: "Two tickets for Saturday, row 7", when: "Yesterday 11:20 AM", from: "Mail", text: "Two tickets for Saturday, row 7" },
  { id: 12, kind: "text", title: "0.75 l water, 500 g flour, 10 g salt", when: "Tuesday 7:05 PM", from: "Notes", text: "0.75 l water, 500 g flour, 10 g salt" },
];

export const snippets: Copy[] = [
  { id: 101, kind: "snippet", title: "Address", when: "Lindenstraße 12, 10969 Berlin", text: "Lindenstraße 12, 10969 Berlin" },
  { id: 102, kind: "snippet", title: "Thanks for the report", when: "Thank you for the report. I can see it here too…", text: "Thank you for the report. I can see it here too, and will write again once it is fixed. {date}" },
];

const fold = (text: string) => text.toLowerCase().normalize("NFD").replace(/[\u0300-\u036f]/g, "");

/** How many typos are between what was typed and the start of a word. */
function typos(typed: string, word: string) {
  let before: number[] = [], row = Array.from({ length: word.length + 1 }, (_, i) => i);
  for (let i = 1; i <= typed.length; i++) {
    const next = [i];
    for (let j = 1; j <= word.length; j++) {
      const same = typed[i - 1] === word[j - 1];
      next[j] = Math.min(row[j] + 1, next[j - 1] + 1, row[j - 1] + (same ? 0 : 1));
      if (i > 1 && j > 1 && typed[i - 1] === word[j - 2] && typed[i - 2] === word[j - 1]) next[j] = Math.min(next[j], before[j - 2] + 1);
    }
    [before, row] = [row, next];
  }
  return Math.min(...row);
}

/** Like in the app: every word has to be there. From four letters it may have a typo, from eight two. Numbers have to be right. */
export function matches(copy: Copy, query: string) {
  const all = fold([copy.title, copy.text, copy.from, copy.more].join(" "));
  const words = all.split(/[^\p{L}\p{N}]+/u);
  return fold(query).split(/\s+/).filter(Boolean).every((typed) => {
    if (all.includes(typed)) return true;
    const allowed = /\d/.test(typed) || typed.length < 4 ? 0 : typed.length < 8 ? 1 : 2;
    return allowed > 0 && words.some((word) => word.length >= 3 && typos(typed, word) <= allowed);
  });
}

export const isIn = (copy: Copy, filter: Filter) => (filter === "snippet" || copy.kind !== "snippet") && (filter === "all" || (filter === "pinned" ? copy.pinned : copy.kind === filter));

/** What is written while nobody uses the demo: some words, what is searched for, and which copy is pasted. */
export const scenes = [
  { write: "Hi Sam, here is what we agreed on. ", search: "meting", id: 5 },
  { write: "And this is from the cafe:", search: "cofee", id: 8 },
  { write: "The new blue is ", search: "0b2", id: 7 },
];

import { createElement, type ReactNode } from "react";
import en from "./en.json";
import languages from "./languages.json";

export { languages };
export type Key = keyof typeof en;

// One file per language, fetched only when that language is shown.
const files = import.meta.glob<{ default: Record<string, string> }>("./locales/*.json");
const base = import.meta.env.BASE_URL;
const rightToLeft = ["ar", "he"];
// Onest does not have these letters, and a word in two fonts is hard to read.
const systemFont = ["ar", "el", "he", "hi", "ja", "ko", "th", "vi", "zh-Hans", "zh-Hant"];

const slug = (code: string) => code.toLowerCase();

/** de/ is German. Without a language in the address, it is the browser's. */
function fromAddress() {
  const first = location.pathname.slice(base.length).split("/")[0].toLowerCase();
  return languages.find((item) => slug(item.code) === first)?.code;
}

/** What some languages are called here. */
const others: Record<string, string> = { pt: "pt-br", no: "nb", nn: "nb", sr: "sr-latn" };

function fromBrowser() {
  for (const tag of navigator.languages ?? [navigator.language]) {
    const lower = tag.toLowerCase();
    const primary = lower.split("-")[0];
    const chinese = /-(tw|hk|mo|hant)/.test(lower) ? "zh-hant" : "zh-hans";
    const wanted = [lower, primary === "zh" ? chinese : others[primary] ?? primary];
    const found = languages.find((item) => wanted.includes(slug(item.code)));
    if (found) return found.code;
  }
}

const chosen = fromAddress();
export const language = chosen ?? fromBrowser() ?? "en";
/** Where the pages of this address start: /odd-clipboard/ or /odd-clipboard/de/. */
export const start = chosen ? `${base}${slug(chosen)}/` : base;

/** The blog is only in English, at one address. */
export const blog = `${base}blog/`;
export const isMain = start === base;

const direction = rightToLeft.includes(language) ? "rtl" : "ltr";

let strings: Record<string, string> = en;

/** Call once, before anything is drawn. Text that is not translated yet stays English. */
export async function loadLanguage() {
  const load = files[`./locales/${language}.json`];
  if (load) strings = { ...en, ...(await load()).default };
  const html = document.documentElement;
  html.lang = language;
  html.dir = direction;
  html.classList.toggle("system-font", systemFont.includes(language));
}

export function t(key: Key, values?: Record<string, string | number>) {
  const text = strings[key];
  return values ? text.replace(/\{(\w+)\}/g, (whole, name) => String(values[name] ?? whole)) : text;
}

/** For a sentence with a link in it, written as "before [the link] after". */
export function linked(key: Key): [string, string, string] {
  const [, before, link, after] = /^(.*)\[(.*)\](.*)$/s.exec(t(key)) ?? ["", t(key), "", ""];
  return [before, link, after];
}

/** For a text with links in it, each written as "[Name]". The names are the same in every language. */
export function withLinks(key: Key, links: Record<string, string>): ReactNode {
  return t(key).split(/\[([^\]]+)\]/).map((part, i) => (i % 2 ? createElement("a", { key: i, href: links[part], target: "_blank", rel: "noopener noreferrer" }, part) : part));
}

/** The same page in another language. */
export function addressIn(code: string) {
  return `${base}${slug(code)}/${location.pathname.slice(start.length)}`;
}

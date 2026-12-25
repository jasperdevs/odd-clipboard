// Gives every page in every language its own address, like /de/downloads/, with its own title and description, so links
// and search results open there. Also writes the text of the page into it, because search engines and AI
// assistants often do not run the script that draws the page, and 404.html, llms.txt, robots.txt and sitemap.xml.
import { mkdir, readdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { commands } from "../src/data/commands.ts";
import { speeds } from "../src/data/speed.ts";
import { checkPosts, dateText, questionsIn, readPosts, released } from "./blog.mjs";

const scriptDir = path.dirname(fileURLToPath(import.meta.url));
const docsDir = path.resolve(scriptDir, "../dist");
const i18nDir = path.resolve(scriptDir, "../src/i18n");
const { address: site, repository } = JSON.parse(await readFile(path.resolve(scriptDir, "../site.config.json"), "utf8"));
const base = new URL(site).pathname;
const rightToLeft = ["ar", "he"];

const readJson = async (file) => JSON.parse(await readFile(path.join(i18nDir, file), "utf8"));
const en = await readJson("en.json");
const languages = await readJson("languages.json");
const strings = { en };
for (const { code } of languages) {
  if (code !== "en") strings[code] = await readJson(`locales/${code}.json`);
}

const { apps, rows, sources } = JSON.parse(await readFile(path.resolve(scriptDir, "../src/data/comparison.json"), "utf8"));
const repo = `https://github.com/${repository}`;
const discord = "https://discord.gg/SbqR2C2wBC", suite = "https://jasperdevs.github.io/odd-suite/";
const { downloads } = JSON.parse(await readFile(path.resolve(scriptDir, "../src/data/numbers.json"), "utf8"));
const posts = await readPosts();
await checkPosts(posts);
const escape = (text) => text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");

/** What the home page says, in the order it says it. */
function contents(s) {
  const pairs = (keys, first, second) => keys.map((key) => [s[key + first], s[key + second]]);
  const keysOf = (start, end) => Object.keys(en).filter((key) => key.startsWith(start) && key.endsWith(end)).map((key) => key.slice(0, -end.length));
  return {
    features: pairs(keysOf("f.", ".t"), ".t", ".d"),
    facts: pairs(keysOf("fact.", ".t").filter((key) => key !== "fact.fast" || speeds.length), ".t", ".d"),
    questions: pairs(keysOf("q.", ".q"), ".q", ".a"),
    comparison: rows.map(([feature, ...cells]) => [s[feature], ...cells.map(([mark, note]) => [mark && s[`c.${mark}`], note && (s[note] ?? note)].filter(Boolean).join(": "))]),
  };
}

/** Where the links in the texts go, which are written as "[Name]". */
const links = { Discord: discord, GitHub: `${repo}/issues`, "GPL-3.0": `${repo}/blob/main/LICENSE`, OddSuite: suite };
const linked = (text) => escape(text).replace(/\[([^\]]+)\]/g, (all, name) => (links[name] ? `<a href="${links[name]}">${name}</a>` : name));
const plain = (text) => text.replace(/\[([^\]]+)\]/g, "$1");
const asMarkdown = (text) => text.replace(/\[([^\]]+)\]/g, (all, name) => (links[name] ? `[${name}](${links[name]})` : name));
const list = (items) => `<dl>${items.map(([a, b]) => `<dt>${escape(a)}</dt><dd>${linked(b)}</dd>`).join("")}</dl>`;
const seconds = (ms) => (ms < 1000 ? `${ms} ms` : ms < 60_000 ? `${+(ms / 1000).toFixed(1)} s` : `${+(ms / 60_000).toFixed(1)} min`);
const words = (s) => s[speeds.length ? "home.fast" : "home.words"];
function table(s) {
  const row = (cells, tag) => `<tr>${cells.map((cell) => `<${tag}>${escape(cell)}</${tag}>`).join("")}</tr>`;
  return `<table>${row(["", ...apps], "th")}${contents(s).comparison.map((cells) => row(cells, "td")).join("")}</table><p>${escape(s["home.compareNote"])}</p>`;
}

function asHtml(s) {
  const { features, facts, questions } = contents(s);
  return `<h1>OddClipboard: ${escape(s["home.tagline"])}</h1><p>${escape(`${s["home.desc"]} ${words(s)}`)}</p>`
    + `<p>${released ? `<a href="${base}downloads/">${escape(s["home.download"])}</a> ` : `${escape(s["home.coming"])} `}<a href="${repo}">GitHub</a></p>`
    + `<h2>${escape(s["home.everything"])}</h2>${list(features)}`
    + `<h2>${escape(s["home.good"])}</h2>${list(facts)}`
    + (commands.length ? `<h2>${escape(s["cmd.t"])}</h2><p>${escape(s["cmd.p"])}</p>${commands.map(({ what, line }) => `<h3>${escape(what)}</h3><pre>${escape(line)}</pre>`).join("")}<p><a href="${repo}/blob/main/docs/COMMANDS.md">${escape(s["cmd.all"])}</a></p>` : "")
    + (speeds.length ? `<h2>${escape(s["speed.t"])}</h2>${speeds.map(({ what, how, source, runs }) => `<h3>${escape(what)}</h3><ul>${runs.map(({ name, ms }) => `<li>${escape(name)}: ${seconds(ms)}</li>`).join("")}</ul><p>${escape(how)} <a href="${source}">${escape(s["speed.repeat"])}</a></p>`).join("")}` : "")
    + `<h2>${escape(s["home.compare"])}</h2>${table(s)}`
    + `<h2>${escape(s["home.questions"])}</h2>${list(questions)}`;
}


const paragraphs = (texts) => texts.map((text) => `<p>${escape(text.replace(/[[\]]/g, ""))}</p>`).join("");
/** What works on which system. */
const limits = (s) => Object.keys(en).filter((key) => key.startsWith("sys.")).map((key) => s[key]);
/** Every page: its address, and what it says in a language. */
const pages = [
  { path: "", title: (s) => s["meta.title"], about: (s) => s["meta.desc"], text: asHtml },
  {
    path: "features/", title: (s) => `${s["nav.features"]} - OddClipboard`, about: (s) => s["ft.intro"],
    text: (s) => `<h1>${escape(s["nav.features"])}</h1>${list(contents(s).features)}<h2>${escape(s["ft.systems"])}</h2>${paragraphs(limits(s))}`,
  },
  {
    path: "compare/", title: (s) => `${s["nav.compare"]} - OddClipboard`, about: (s) => s["cp.intro"],
    text: (s) => `<h1>${escape(s["nav.compare"])}</h1>${table(s)}<h2>${escape(s["cp.who"])}</h2>`
      + list([["cp.odd", released ? "cp.oddReady.d" : "cp.odd.d"], ...["windows", "ditto", "copyq", "maccy", "paste"].map((app) => [`cp.${app}`, `cp.${app}.d`])].map(([a, b]) => [s[a], s[b]]))
      + `<h2>${escape(s["cp.sources"])}</h2><ul>${sources.flatMap(([app, links]) => links.map(([name, url]) => `<li><a href="${url}">${escape(`${app}: ${name}`)}</a></li>`)).join("")}</ul>`,
  },
  {
    path: "downloads/", title: (s) => `${s["nav.downloads"]} - OddClipboard`, about: (s) => (released ? `${s["dl.intro"]} ${s["sys.windows"]} ${s["sys.mac"]}` : `${s["dl.introSoon"]} ${s["dl.soon.d"]}`),
    text: (s) => `<h1>${escape(s["nav.downloads"])}</h1>`
      + (released ? `<ul>${released.assets.map(({ name, browser_download_url }) => `<li><a href="${browser_download_url}">${name}</a></li>`).join("")}</ul>` : paragraphs([s["dl.introSoon"]]) + `<h2>${escape(s["dl.soon"])}</h2>` + paragraphs([s["dl.soon.d"], s["dl.hear"]]))
      + paragraphs(limits(s)),
  },
  {
    path: "donate/", title: (s) => `${s["nav.donate"]} - OddClipboard`, about: (s) => s["dn.intro"],
    text: (s) => `<h1>${escape(s["nav.donate"])}</h1>${paragraphs([s["dn.intro"], s["dn.kofi.d"], s["dn.paypal.d"], s["dn.star.d"]])}`,
  },
  {
    path: "privacy/", title: (s) => `${s["foot.privacy"]} - OddClipboard`, about: (s) => s["pv.intro"],
    text: (s) => `<h1>${escape(s["foot.privacy"])}</h1>${paragraphs([s["pv.intro"]])}`
      + Object.keys(en).filter((key) => /^pv\.\w+\./.test(key)).map((key) => key.endsWith(".t") ? `<h2>${escape(s[key])}</h2>` : paragraphs([s[key]])).join(""),
  },
];

// English is at the start and not at en/ too, or search engines see the same page twice and split what they know about it.
const address = (code, page) => `${site}${code === "en" ? "" : `${code.toLowerCase()}/`}${page}`;

/** What the app is, in a form that search engines read. */
function structured(code) {
  const s = strings[code];
  const { features, questions } = contents(s);
  return {
    "@context": "https://schema.org",
    "@graph": [
      { "@type": "WebSite", "@id": `${site}#website`, name: "OddClipboard", url: site, inLanguage: languages.map((language) => language.code) },
      {
        "@type": "SoftwareApplication", "@id": `${site}#app`, name: "OddClipboard", url: address(code, ""), inLanguage: code, description: s["meta.desc"],
        applicationCategory: "UtilitiesApplication", operatingSystem: "Windows 10, Windows 11, macOS, Linux",
        ...(released ? { softwareVersion: released.tag_name.replace(/^v/, ""), datePublished: released.published_at.slice(0, 10), releaseNotes: released.html_url, downloadUrl: `${site}downloads/` } : {}),
        license: "https://www.gnu.org/licenses/gpl-3.0.html",
        isAccessibleForFree: true, offers: { "@type": "Offer", price: "0", priceCurrency: "USD" },
        image: `${site}assets/site/icon-512.png`, screenshot: ["open", "search", "looks"].map((name) => `${site}assets/site/${name}.webp`),
        featureList: features.map(([name]) => name), sameAs: [repo], author: { "@type": "Person", name: "jasperdevs", url: "https://github.com/jasperdevs" },
        ...(downloads ? { interactionStatistic: { "@type": "InteractionCounter", interactionType: "https://schema.org/DownloadAction", userInteractionCount: downloads } } : {}),
      },
      { "@type": "FAQPage", "@id": `${address(code, "")}#questions`, inLanguage: code, mainEntity: questions.map(([name, text]) => ({ "@type": "Question", name, acceptedAnswer: { "@type": "Answer", text: plain(text) } })) },
    ],
  };
}

const indexPath = path.join(docsDir, "index.html");
const html = (await readFile(indexPath, "utf8")).replace(/\r\n/g, "\n");
const swap = (text, from, to) => {
  if (!text.includes(from)) throw new Error(`The page has no ${from}`);
  return text.replaceAll(from, () => to);
};
const root = '<div id="root"></div>';
const canonical = `<link rel="canonical" href="${site}" />`;
const openGraphUrl = `<meta property="og:url" content="${site}" />`;
const attribute = (text) => escape(text).replace(/"/g, "&quot;");

// The files of the font and of the language are asked for right away, not after the script has found out it needs them.
const built = await readdir(path.join(docsDir, "assets"));
const font = built.find((name) => /^onest-latin-wght-normal-.*\.woff2$/.test(name));
const systemFont = /const systemFont = \[([^\]]*)\]/.exec(await readFile(path.join(i18nDir, "index.ts"), "utf8"))[1];
// The headings have their own font, but not in these languages: it does not have their letters.
const headings = `<link rel="preload" href="${base}assets/fonts/Oddface-Regular.woff2" as="font" type="font/woff2" crossorigin />`;
const withoutOddface = ["ar", "bg", "el", "he", "hi", "ja", "ko", "ru", "th", "uk", "zh"];
function early(code) {
  const words = built.find((name) => name.startsWith(`${code}-`) && /^-[\w-]{8}\.js$/.test(name.slice(code.length)));
  if (code !== "en" && !words) throw new Error(`The site has no file for ${code}`);
  return [
    systemFont.includes(`"${code}"`) || !font ? "" : `<link rel="preload" href="${base}assets/${font}" as="font" type="font/woff2" crossorigin />`,
    withoutOddface.includes(code.split("-")[0]) ? "" : headings,
    words ? `<link rel="modulepreload" crossorigin href="${base}assets/${words}" />` : "",
  ].filter(Boolean);
}

function write(code, { path: page, title, about, text }) {
  const s = strings[code];
  const alternates = languages.length < 2 ? [] : [
    `<link rel="alternate" hreflang="x-default" href="${address("en", page)}" />`,
    ...languages.map((language) => `<link rel="alternate" hreflang="${language.code}" href="${address(language.code, page)}" />`),
  ];
  let out = swap(html, '<html lang="en"', `<html lang="${code}"${rightToLeft.includes(code) ? ' dir="rtl"' : ""}`);
  out = swap(out, canonical, [`<link rel="canonical" href="${address(code, page)}" />`, ...alternates, ...early(code)].join("\n    "));
  out = swap(out, openGraphUrl, `<meta property="og:url" content="${address(code, page)}" />`);
  out = swap(out, en["meta.title"], attribute(title(s)));
  out = swap(out, en["meta.desc"], attribute(about(s)));
  out = swap(out, "</head>", `${page ? "" : `  <script type="application/ld+json">${JSON.stringify(structured(code)).replace(/</g, "\\u003c")}</script>\n  `}</head>`);
  return swap(out, root, `${root}\n    <noscript><main class="wrap no-script">${text(s)}<p><a href="${base}">OddClipboard</a> · ${pages.filter((other) => other.path).map((other) => `<a href="${base}${other.path}">${escape(other.title(s).split(" - ")[0])}</a>`).join(" · ")} · <a href="${base}blog/">Blog</a> · <a href="${repo}">GitHub</a> · <a href="${discord}">Discord</a> · ${linked(s["foot.suite"])}</p></main></noscript>`);
}

const save = async (folder, text) => {
  await mkdir(path.join(docsDir, folder), { recursive: true });
  await writeFile(path.join(docsDir, folder, "index.html"), text);
};
for (const page of pages) {
  await save(page.path, write("en", page));
  if (languages.length > 1) for (const { code } of languages) await save(`${code.toLowerCase()}/${page.path}`, write(code, page));
}

// The blog is only in English. Its text is in the page itself, where it can be read before the script has drawn the rest.
const blogAbout = "Guides and comparisons about copying and pasting on Windows, Mac, and Linux.";
const card = ({ about }) => `<article class="post-card"><img src="${base}assets/site/${about.picture}.webp" alt="" width="1200" height="800" loading="lazy" /><div><p class="kind">${about.group}</p><h2><a href="${base}blog/${about.slug}/">${escape(about.title)}</a></h2><p>${escape(about.description)}</p><p class="when">${dateText(about.updated)}</p></div></article>`;
function writeEnglish(page, title, about, structure, body) {
  let out = swap(html, canonical, [`<link rel="canonical" href="${site}${page}" />`, `<link rel="alternate" type="application/rss+xml" title="OddClipboard" href="${site}blog/feed.xml" />`, ...early("en")].join("\n    "));
  out = swap(out, openGraphUrl, `<meta property="og:url" content="${site}${page}" />`);
  out = swap(out, en["meta.title"], attribute(title));
  out = swap(out, en["meta.desc"], attribute(about));
  out = swap(out, "</head>", `  <script type="application/ld+json">${JSON.stringify({ "@context": "https://schema.org", "@graph": structure }).replace(/</g, "\\u003c")}</script>\n  </head>`);
  return swap(out, root, `<div id="root"><header class="nav"><div class="wrap"><a class="brand" href="${base}">OddClipboard</a></div></header><main>${body}</main></div>`);
}
const crumbs = (...parts) => ({ "@type": "BreadcrumbList", itemListElement: parts.map(([name, page], i) => ({ "@type": "ListItem", position: i + 1, name, item: `${site}${page}` })) });
const publisher = { "@type": "Organization", name: "OddClipboard", url: site, logo: `${site}assets/site/icon-512.png` };
await save("blog", writeEnglish("blog/", "Blog - OddClipboard", blogAbout,
  [{ "@type": "Blog", name: "OddClipboard blog", url: `${site}blog/`, description: blogAbout, publisher, blogPost: posts.map(({ about }) => ({ "@type": "BlogPosting", headline: about.title, url: `${site}blog/${about.slug}/`, datePublished: about.date })) }, crumbs(["OddClipboard", ""], ["Blog", "blog/"])],
  `<div class="wrap blog"><header class="blog-header"><h1>Blog</h1><p>${blogAbout}</p></header><div class="posts">${posts.map(card).join("")}</div></div>`));
for (const { about, html: text } of posts) {
  const page = `blog/${about.slug}/`, asked = questionsIn(text);
  await save(`blog/${about.slug}`, writeEnglish(page, `${about.title} - OddClipboard`, about.description, [
    { "@type": "BlogPosting", headline: about.title, description: about.description, url: `${site}${page}`, mainEntityOfPage: `${site}${page}`, datePublished: about.date, dateModified: about.updated, inLanguage: "en", image: `${site}assets/site/${about.picture}.webp`, author: publisher, publisher },
    crumbs(["OddClipboard", ""], ["Blog", "blog/"], [about.title, page]),
    ...(asked.length ? [{ "@type": "FAQPage", mainEntity: asked.map(([name, answer]) => ({ "@type": "Question", name, acceptedAnswer: { "@type": "Answer", text: answer } })) }] : []),
  ], `<article class="wrap post"><header class="post-header"><p class="kind"><a href="${base}blog/">Blog</a> / ${about.group}</p><h1>${escape(about.title)}</h1><p class="intro">${escape(about.description)}</p><p class="by">OddClipboard<span>${dateText(about.updated)}</span><span>${about.minutes} min read</span></p></header><div class="post-text">${text}</div></article>`));
}
await writeFile(path.join(docsDir, "blog/feed.xml"), `<?xml version="1.0" encoding="UTF-8"?>
<rss version="2.0" xmlns:atom="http://www.w3.org/2005/Atom"><channel>
<title>OddClipboard blog</title><link>${site}blog/</link><description>${blogAbout}</description><language>en</language>
<atom:link href="${site}blog/feed.xml" rel="self" type="application/rss+xml" />
${posts.map(({ about }) => `<item><title>${escape(about.title)}</title><link>${site}blog/${about.slug}/</link><guid>${site}blog/${about.slug}/</guid><pubDate>${new Date(`${about.date}T12:00:00Z`).toUTCString()}</pubDate><description>${escape(about.description)}</description></item>`).join("\n")}
</channel></rss>
`);

// An address that does not exist: the site itself says so, and search engines leave it out.
const lost = swap(swap(html, canonical, `<meta name="robots" content="noindex" />\n    ${headings}`), en["meta.title"], "404 - OddClipboard");
await writeFile(path.join(docsDir, "404.html"), swap(lost, root, `${root}\n    <noscript><p>${escape(en["nf.text"])} <a href="${base}">${escape(en["nf.back"])}</a></p></noscript>`));

const { features, facts, questions, comparison } = contents(en);
const items = (list) => list.map(([a, b]) => `- **${a}**: ${b}`).join("\n");
await writeFile(path.join(docsDir, "llms.txt"), `# OddClipboard

> OddClipboard is a free, open-source clipboard history app for Windows, macOS, and Linux. ${en["home.desc"]} ${released ? "" : en["home.soon"]}

- [Website](${site})
- [Features and what works on which system](${site}features/)
- [Comparison with other clipboard apps](${site}compare/)
- [Downloads](${site}downloads/) ${released ? `Newest version: ${released.tag_name}` : `${en["dl.soon"]}.`}
- [Privacy](${site}privacy/)
- [Blog](${site}blog/)
- [Source code, GPL-3.0](${repo})
- [Discord, for help with all apps of the family](${discord})
- [OddSuite, the family of apps it is part of](${suite})
- [OddSnap, its sibling, a free screenshot app](https://getoddsnap.com/)

## Features

${items(features)}

## Good to know

${items(facts.map(([a, b]) => [a, asMarkdown(b)]))}

## What works where

${limits(en).map((text) => `- ${text}`).join("\n")}

## Compared with ${apps.slice(1).join(", ")} (December 2026)

| | ${apps.join(" | ")} |
|${" --- |".repeat(apps.length + 1)}
${comparison.map((cells) => `| ${cells.join(" | ")} |`).join("\n")}

## Guides and comparisons

${posts.map(({ about }) => `- [${about.title}](${site}blog/${about.slug}/): ${about.description}`).join("\n")}

## Questions

${questions.map(([q, a]) => `### ${q}\n\n${asMarkdown(a)}`).join("\n\n")}
`);
await writeFile(path.join(docsDir, "robots.txt"), `User-agent: *\nAllow: /\n\nSitemap: ${site}sitemap.xml\n`);
await writeFile(path.join(docsDir, "sitemap.xml"), `<?xml version="1.0" encoding="UTF-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
${pages.flatMap((page) => languages.map(({ code }) => address(code, page.path))).map((url) => `  <url><loc>${url}</loc></url>`).join("\n")}
  <url><loc>${site}blog/</loc></url>
${posts.map(({ about }) => `  <url><loc>${site}blog/${about.slug}/</loc><lastmod>${about.updated}</lastmod></url>`).join("\n")}
</urlset>
`);

// node scripts/make-pictures.mjs <folder with the pictures of the windows> [name ...]
//
// Makes the site's pictures out of the pictures of the app's windows, which the app's own checks draw. Newer ones with the
// same names replace the old ones: run it again. Without names it makes all of them, and the social picture and those of the
// README too. The icons are not from here: the family's logo tool makes them. It needs Edge or Chrome, which it runs without a window. BROWSER says where that is.
import { spawn } from "node:child_process";
import { existsSync } from "node:fs";
import { mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const out = path.join(root, "site/public/assets/site"), readme = path.join(root, "assets/readme");
const [folder, ...only] = process.argv.slice(2);
if (!folder) throw new Error("Which folder has the pictures of the windows?");

const logo = (await readFile(path.join(root, "assets/logo/logo.path"), "utf8")).trim();
const word = await readFile(path.join(root, "assets/logo/wordmark.svg"), "utf8");
// The shades of OddClipboard's color, from tokens.css. Pictures look the same in light and dark.
const tokens = await readFile(path.join(root, "site/src/tokens.css"), "utf8");
const [shades] = /\[data-app="OddClipboard"\] \{[^}]*\}/.exec(tokens);
const color = (name) => new RegExp(`--${name}: (#\\w+)`).exec(shades)[1];
const font = pathToFileURL(path.join(root, "site/node_modules/@fontsource-variable/onest/files/onest-latin-wght-normal.woff2")).href;

/** A window of the app: its picture, how wide it is shown, and where. The pictures have 1.5 pixels for each one of the app. */
const win = (name, width, x, y, more = "") => {
  const file = path.join(folder, `${name}.png`);
  if (!existsSync(file)) throw new Error(`${file} is not there`);
  return `<img class="win ${name.split("-")[0]}" src="${pathToFileURL(file).href}" style="width:${width}px;left:${x}px;top:${y}px;${more}">`;
};
const keys = (list, x, y, more = "") => `<div class="keys" style="left:${x}px;top:${y}px;${more}">${list.map((key) => `<kbd>${key}</kbd>`).join("")}</div>`;
/** What someone is writing in, behind the app's window. */
const paper = (title, body, x, y, w, h) => `<div class="paper" style="left:${x}px;top:${y}px;width:${w}px;height:${h}px"><header>${title}</header><div>${body}</div></div>`;
const caret = '<i class="caret"></i>';
const change = (name, from, to) => `<li><b>${name}</b><span>${from}</span><span class="to">${to}</span></li>`;

// The features, in the order of src/data/features.ts.
const features = {
  "open": paper("Message to Sam", `<p>Hi Sam,</p><p>thanks for the photos!</p><p>About tonight: ${caret}</p>`, 70, 90, 760, 560) + win("windows-dark-Clipboard", 470, 610, 200) + keys(["Win", "V"], 118, 520),
  "search": win("mac-light-ClipboardSearch", 1080, 60, 90),
  "words": win("windows-dark-ClipboardSearch", 1300, 50, 60),
  "kinds": win("linux-light-Clipboard", 1240, -20, 60),
  "newest": win("windows-light-Clipboard", 840, 50, -60) + keys(["Ctrl", "3"], 940, 330),
  "paste": paper("Message to Sam", `<p>Hi Sam,</p><p>thanks for the photos! About tonight:</p><p>See you at half past seven!${caret}</p>`, 150, 110, 900, 580) + keys(["Enter"], 200, 560),
  "plain": paper("Notes", `<p class="was">Meeting on <em>Thursday at 10:00</em></p>${keys(["Shift", "Enter"], 0, 0, "position:static;margin:34px 0")}<p>Meeting on Thursday at 10:00${caret}</p>`, 150, 110, 900, 580),
  "several": paper("Summary", `<p>See you at half past seven!</p><p>def greet(name):<br>&nbsp;&nbsp;print(f"Hello, {name}!")</p><p>https://en.wikipedia.org/wiki/<br>Clipboard_(computing)${caret}</p>`, 60, 110, 760, 540) + win("mac-dark-ClipboardMarked", 520, 620, 90),
  "edit": win("linux-dark-Edit", 940, 130, 60),
  "change": paper("Paste changed", `<ul class="changes">${change("Upper case", "half past seven", "HALF PAST SEVEN")}${change("Title case", "meeting notes", "Meeting Notes")}${change("One line", "Lindenstraße 12<br>Berlin", "Lindenstraße 12 Berlin")}${change("Without tracking", "shop.com/?utm_source=mail", "shop.com")}${change("Tidy JSON", '{"a":1,"b":2}', '{<br>&nbsp;&nbsp;"a": 1,<br>&nbsp;&nbsp;"b": 2<br>}')}</ul>`, 130, 80, 940, 640),
  "everything": win("mac-light-Clipboard", 560, 70, 60) + win("mac-dark-Clipboard", 560, 570, 130),
  "pin": win("linux-dark-Clipboard", 1130, 35, -640),
  "groups": win("mac-dark-Clipboard", 620, 80, 60) + win("mac-dark-Ask", 640, 470, 400),
  "snippets": win("mac-dark-Snippet", 900, 150, 40),
  "limits": win("windows-dark-History", 1080, 60, 60),
  "encrypted": win("windows-dark-Privacy", 1500, -340, 60),
  "secrets": win("windows-dark-Privacy", 1500, -340, -380),
  "leave-out": win("linux-dark-Privacy", 1500, -380, -430),
  "pause": win("windows-dark-Privacy", 1800, -470, -190),
  "delete": win("windows-light-Question", 900, 150, 220),
  "looks": win("mac-light-Clipboard", 470, 30, 70) + win("linux-dark-Clipboard", 470, 700, 70) + win("windows-dark-Clipboard", 500, 350, 150),
  "shortcuts": win("windows-dark-General", 1080, 60, 60),
  "keyboard": win("linux-dark-Clipboard", 540, 110, 70) + keys(["↑", "↓"], 740, 150) + keys(["Enter"], 740, 280) + keys(["Ctrl", "P"], 740, 410) + keys(["Delete"], 740, 540),
  "links": win("windows-dark-General", 1500, -340, -430),
};

/** What is behind the windows: the color, and one very large logo in a lighter shade. */
const wall = (w, h) => `<div class="wall"><svg viewBox="46 46 420 420" style="width:${w * 0.86}px;left:${w * 0.42}px;top:${h * -0.42}px"><path fill-rule="evenodd" d="${logo}"/></svg></div>`;
const names = '<div class="systems"><span>Windows</span><span>Mac</span><span>Linux</span></div>';
const text = "A free clipboard history app for Windows, Mac, and Linux";
const feature = (body) => ({ w: 1200, h: 800, body: wall(1200, 800) + body });
const card = (w, h) => ({ w, h, body: `<div class="card" style="width:${w}px;height:${h}px"><div class="logo-big"><svg viewBox="46 46 420 420"><path fill-rule="evenodd" d="${logo}"/></svg></div><div class="card-text">${word}<p>${text}</p></div>${win("windows-dark-Clipboard", h * 0.62, w * 0.655, h * 0.12)}</div>` });
const allThree = { w: 2400, h: 1240, body: wall(2400, 1240) + win("windows-dark-Clipboard", 700, 90, 150) + win("mac-light-Clipboard", 700, 850, 150) + win("linux-dark-Clipboard", 700, 1610, 150) + names };
/** A button of the README: an icon and a word. */
const badge = (w, icon, name) => ({ w, h: 144, clear: true, type: "png", to: readme, body: `<div class="badge"><svg viewBox="0 0 24 24">${icon}</svg>${name}</div>` });

/** Each picture: where it goes, how large it is, and what is on it. */
const pictures = {
  ...Object.fromEntries(Object.entries(features).map(([name, body]) => [`${name}.webp`, { ...feature(body), to: out }])),
  "all-three.webp": { ...allThree, to: [out, readme] },
  "social.png": { ...card(1280, 640), type: "png", to: out },
  "banner.webp": { ...card(1600, 640), to: readme },
  "website.png": badge(429, '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3c5 5.500 5 12.500 0 18M12 3c-5 5.500-5 12.500 0 18"/>', "Website"),
  "report.png": badge(660, '<path d="M4 4h16v13H11l-4 4v-4H4zM12 7.500v3.500M12 14v.01"/>', "Report a problem"),
};

const page = ({ w, h, body }) => `<!doctype html><meta charset="utf-8"><style>
@font-face { font-family: Onest; src: url("${font}"); font-weight: 100 900; }
* { box-sizing: border-box; margin: 0; }
body { position: relative; width: ${w}px; height: ${h}px; overflow: hidden; font: 400 30px/1.45 Onest; color: #14171a; }
.wall { position: absolute; inset: 0; overflow: hidden; background: ${color("brand-solid")}; } .wall svg { position: absolute; rotate: 14deg; fill: ${color("brand-light")}; }
.win { position: absolute; filter: drop-shadow(0 0 1px rgb(0 0 0 / .5)) drop-shadow(0 24px 44px rgb(0 0 0 / .34)); }
.win.windows { border-radius: 14px; }
.paper { position: absolute; overflow: hidden; border-radius: 16px; background: #fff; box-shadow: 0 24px 60px rgb(0 0 0 / .3); }
.paper header { padding: 20px 30px; border-bottom: 2px solid #dfe3e8; font-weight: 600; font-size: 26px; }
.paper > div { padding: 34px 48px; }
.paper p + p { margin-top: 22px; }
.caret { display: inline-block; width: 3px; height: 1.15em; margin-left: 3px; vertical-align: -.2em; background: #14171a; }
.was { font: 600 46px/1.3 Georgia, serif; color: ${color("brand-light")}; } .was em { color: ${color("brand-solid")}; text-decoration: underline; }
.keys { position: absolute; display: flex; gap: 12px; }
kbd { display: grid; place-items: center; min-width: 78px; height: 72px; padding-inline: 22px; border-radius: 14px; background: ${color("brand-solid")}; color: #fff; font: 600 32px Onest; box-shadow: 0 0 0 5px #fff, 0 16px 34px rgb(0 0 0 / .28); }
.changes { padding: 0; list-style: none; font-size: 25px; line-height: 1.3; }
.changes li { display: grid; grid-template-columns: 215px 1fr 300px; gap: 20px; align-items: center; padding-block: 14px; border-top: 2px solid ${color("band")}; color: #59616b; }
.changes li:first-child { border: 0; padding-top: 0; } .changes b { color: #14171a; font-weight: 600; } .changes .to { color: ${color("brand-solid")}; font-weight: 550; }
.systems span { position: absolute; bottom: 70px; width: 700px; text-align: center; color: #fff; font-size: 52px; font-weight: 600; } .systems span:nth-child(1) { left: 90px; } .systems span:nth-child(2) { left: 850px; } .systems span:nth-child(3) { left: 1610px; }
.card { position: relative; overflow: hidden; background: ${color("brand-solid")}; color: #fff; }
.logo-big { position: absolute; left: -210px; bottom: -330px; width: 720px; rotate: 14deg; fill: ${color("brand-light")}; }
.card-text { position: absolute; left: 6%; top: 50%; width: 55%; translate: 0 -50%; } .card-text svg { display: block; width: 100%; }
.card-text p { margin-top: 26px; font-size: 40px; font-weight: 600; line-height: 1.25; letter-spacing: -.02em; }
.badge { display: flex; align-items: center; justify-content: center; gap: 34px; width: 100%; height: 100%; border-radius: 36px; background: ${color("raised-on-band")}; color: ${color("brand-over")}; font: 600 50px/1 Onest; }
.badge svg { width: 58px; fill: none; stroke: currentColor; stroke-width: 2.2; stroke-linecap: round; stroke-linejoin: round; }
</style>${body}`;

const browser = [process.env.BROWSER, "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe", "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome", "/usr/bin/google-chrome"].find((file) => file && existsSync(file));
const temp = await mkdtemp(path.join(tmpdir(), "oddclipboard-pictures-"));
const port = 9222 + Math.floor(Math.random() * 500);
const running = spawn(browser, ["--headless=new", `--remote-debugging-port=${port}`, `--user-data-dir=${path.join(temp, "profile")}`, "--no-first-run", "--mute-audio", "--hide-scrollbars", "--allow-file-access-from-files", "about:blank"], { stdio: "ignore", windowsHide: true });
const sleep = (ms) => new Promise((done) => setTimeout(done, ms));
try {
  let target;
  for (let i = 0; i < 80 && !target; i++) {
    await sleep(250);
    target = (await fetch(`http://127.0.0.1:${port}/json`).then((answer) => answer.json()).catch(() => []))?.find((item) => item.type === "page");
  }
  const socket = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((open) => { socket.onopen = open; });
  let last = 0;
  const waiting = new Map();
  socket.onmessage = ({ data }) => { const { id, result, error } = JSON.parse(data); if (id) { const [done, stop] = waiting.get(id); waiting.delete(id); if (error) stop(new Error(error.message)); else done(result); } };
  const ask = (method, params = {}) => new Promise((...both) => { waiting.set(++last, both); socket.send(JSON.stringify({ id: last, method, params })); });

  for (const [name, picture] of Object.entries(pictures)) {
    if (only.length && !only.includes(name.replace(/\.\w+$/, ""))) continue;
    const { w, h, type = "webp", clear, to } = picture, file = path.join(temp, "page.html");
    await writeFile(file, page(picture));
    await ask("Emulation.setDeviceMetricsOverride", { width: w, height: h, deviceScaleFactor: 1, mobile: false });
    await ask("Emulation.setDefaultBackgroundColorOverride", clear ? { color: { r: 0, g: 0, b: 0, a: 0 } } : {});
    await ask("Page.navigate", { url: pathToFileURL(file).href });
    await sleep(400);
    await ask("Runtime.evaluate", { expression: "Promise.all([document.fonts.ready, ...[...document.images].map((image) => image.decode())])", awaitPromise: true });
    const { data } = await ask("Page.captureScreenshot", { format: type, ...(type === "webp" ? { quality: 84 } : {}) });
    for (const place of [to].flat()) {
      await mkdir(place, { recursive: true });
      await writeFile(path.join(place, name), Buffer.from(data, "base64"));
    }
    console.log(name);
  }
  await ask("Browser.close").catch(() => {});
} finally {
  await sleep(500);
  running.kill();
  await rm(temp, { recursive: true, force: true, maxRetries: 10, retryDelay: 300 }).catch(() => {});
}
process.exit(0);

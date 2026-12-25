// node scripts/make-pictures.mjs <folder with the pictures of the windows> [name ...]
//
// Makes the site's pictures out of the pictures of the app's windows, which the app's own checks draw. Newer ones with the
// same names replace the old ones: run it again. Without names it makes all of them, and the social picture and those of the
// README too. The icons are not from here: the family's logo tool makes them. It needs Edge or Chrome, which it runs without a window. BROWSER says where that is.
import { spawn } from "node:child_process";
import { existsSync, readFileSync } from "node:fs";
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

/** How many pixels the pictures of the windows have for each one of the app. */
const sizeOf = (file) => { const head = readFileSync(file).subarray(16, 24); return [head.readUInt32BE(0), head.readUInt32BE(4)]; };
const scaleOf = (system) => sizeOf(path.join(folder, `${system}-dark-Clipboard.png`))[0] / 440;

/** Windows that macOS gives a title bar. The settings have their buttons over the sidebar. */
const titles = { Edit: "Edit copy", Snippet: "Edit snippet" };
const hasSidebar = /^(General|History|Privacy|Snippets)/;
const lights = (x, y) => ["#ff5f57", "#febc2e", "#28c840"].map((fill, i) => `<circle cx="${x + 23 * i}" cy="${y}" r="7" fill="${fill}"/>`).join("");

/** A window of the app, so many times as large as it is, and where. */
const win = (name, zoom, x, y, more = "") => {
  const file = path.join(folder, `${name}.png`);
  if (!existsSync(file)) throw new Error(`${file} is not there`);
  const [system, , window] = name.split("-"), mac = system === "mac";
  const [w, h] = sizeOf(file).map((one) => one / scaleOf(system)), title = mac && titles[window], bar = title ? 32 : 0;
  const framed = mac && (title || hasSidebar.test(window));
  const top = framed ? `<svg viewBox="0 0 ${w} 60" style="width:${w * zoom}px">${lights(title ? 20 : 26, title ? 16 : 27)}${title ? `<text x="${w / 2}" y="21" text-anchor="middle">${title}</text>` : ""}</svg>` : "";
  return `<div class="win" style="width:${w * zoom}px;height:${(h + bar) * zoom}px;left:${x}px;top:${y}px;${framed ? `border-radius:${16 * zoom}px;` : system === "windows" ? `border-radius:${8 * zoom}px;` : ""}${more}">${top}<img src="${pathToFileURL(file).href}" style="top:${bar * zoom}px;width:${w * zoom}px"></div>`;
};
const mac = (name, ...place) => win(`mac-dark-${name}`, ...place);
/** The big black pointer. Its tip is at this place. */
const pointer = (x, y) => `<svg class="pointer" viewBox="-1.5 -1.5 16 24" style="left:${x - 4}px;top:${y - 4}px"><path d="M0 0V17L3.9 13.4 6.4 19.3 9 18.2 6.6 12.5H12Z"/></svg>`;
const keys = (list, x, y, more = "") => `<div class="keys" style="left:${x}px;top:${y}px;${more}">${list.map((key) => `<kbd>${key}</kbd>`).join("")}</div>`;
/** What someone is writing in, behind the app's window. */
const paper = (title, body, x, y, w, h) => `<div class="paper" style="left:${x}px;top:${y}px;width:${w}px;height:${h}px"><header>${title}</header><div>${body}</div></div>`;
const caret = '<i class="caret"></i>';
const field = (name, text) => `<label>${name}<span>${text}</span></label>`;

// The features, in the order of src/data/features.ts. The app is always on a Mac and dark, and what it works on is light.
const features = {
  "open": paper("Message to Sam", `<p>Hi Sam,</p><p>thanks for the photos!</p><p>About tonight: ${caret}</p>`, 60, 90, 760, 620) + mac("Clipboard", 1.12, 640, 100) + keys(["⇧", "⌘", "V"], 118, 520),
  "search": mac("ClipboardLargeTypo", 1.36, 61, 33),
  "words": mac("ClipboardLargeWords", 1.36, 61, 33) + pointer(480, 226),
  "kinds": mac("ClipboardLargeKind", 1.36, 61, 33) + pointer(268, 134),
  "preview": mac("ClipboardLargeWide", 1.3, 80, 32) + pointer(549, 740),
  "paste": paper("Message to Sam", `<p>Hi Sam,</p><p>thanks for the photos!</p><p>About tonight:</p><p>See you at half past seven!${caret}</p>`, 60, 90, 760, 620) + mac("Clipboard", 1.12, 640, 100) + keys(["return"], 118, 590),
  "newest": mac("Clipboard", 1.36, 90, 33) + keys(["⌘", "3"], 800, 340),
  "plain": paper("Notes", `<p class="was">Meeting on <em>Thursday</em></p><p class="was">at <em>10:00</em></p>${keys(["⇧", "return"], 0, 0, "position:static;margin:40px 0")}<p>Meeting on Thursday at 10:00${caret}</p>`, 60, 90, 700, 620) + mac("ClipboardLargeMenu-menu1", 2, 730, 126) + pointer(985, 212),
  "several": paper("Summary", `<p>See you at half past seven!</p><p>def greet(name):<br>&nbsp;&nbsp;print(f"Hello, {name}!")</p><p>https://en.wikipedia.org/wiki/<br>Clipboard_(computing)${caret}</p>`, 60, 90, 760, 620) + mac("ClipboardMarked", 1.12, 640, 100),
  "queue": paper("New address", field("Street", "Lindenstraße 12") + field("City", caret) + field("Country", ""), 60, 90, 700, 620) + mac("Queue", 2.3, 640, 380) + keys(["⌘", "V"], 780, 210),
  "edit": mac("Edit", 1.6, 152, 39) + pointer(860, 716),
  "change": mac("ClipboardLargeMenu", 1.36, 61, 33) + mac("ClipboardLargeMenu-menu1", 1.36, 250, 180) + mac("ClipboardLargeMenu-menu2", 1.36, 512, 244) + pointer(690, 368),
  "snippets": mac("Snippets", 1.4, 40, 40) + pointer(1072, 232),
  "blanks": paper("Message to Sam", `<p>Dear Sam,</p><p>thank you for your message. I will be back on Monday.${caret}</p>`, 60, 60, 860, 470) + mac("Blanks", 1.6, 440, 330) + pointer(1040, 696),
  "links": mac("GeneralPasting", 1.4, 40, 40) + pointer(1078, 626),
  "rules": mac("Rule", 1.38, 269, 36) + pointer(860, 710),
  "everything": mac("ClipboardLargeLink", 1.36, 61, 33),
  "pin": mac("ClipboardPinned", 1.36, 301, 33) + pointer(828, 208),
  "groups": mac("Clipboard", 1.3, 70, 49) + mac("Ask", 1.5, 480, 380) + pointer(1030, 590),
  "share": mac("HistoryEnd", 1.4, 40, -100) + pointer(1010, 330),
  "import": mac("HistoryEnd", 1.4, 40, -110) + pointer(1030, 640),
  "delete": mac("Question", 2, 152, 235) + pointer(908, 500),
  "encrypted": mac("Privacy", 1.4, 40, 40) + pointer(1000, 212),
  "secrets": mac("Privacy", 1.4, 40, 20) + pointer(1040, 485),
  "leave-out": mac("Privacy", 1.4, 40, -130) + pointer(1010, 710),
  "pause": mac("Privacy", 1.4, 40, 40) + pointer(900, 300),
  "looks": win("mac-light-Clipboard", 1.12, 80, 60) + mac("Clipboard", 1.12, 620, 135),
  "shortcuts": mac("GeneralShortcuts", 1.4, 40, 40) + pointer(1056, 528),
  "limits": mac("History", 1.4, 40, 40) + pointer(1092, 222),
  "keyboard": mac("Clipboard", 1.36, 90, 33) + keys(["↑", "↓"], 780, 110) + keys(["return"], 780, 250) + keys(["⌘", "P"], 780, 390) + keys(["⌘", "⌫"], 780, 530),
};

/** What is behind the windows: the color, and one very large logo in a lighter shade. */
const wall = (w, h) => `<div class="wall"><svg viewBox="46 46 420 420" style="width:${w * 0.86}px;left:${w * 0.42}px;top:${h * -0.42}px"><path fill-rule="evenodd" d="${logo}"/></svg></div>`;
const text = "A free clipboard history app for Windows, Mac, and Linux";
const feature = (body) => ({ w: 1200, h: 800, body: wall(1200, 800) + body });
const card = (w, h) => ({ w, h, body: `<div class="card" style="width:${w}px;height:${h}px"><div class="logo-big"><svg viewBox="46 46 420 420"><path fill-rule="evenodd" d="${logo}"/></svg></div><div class="card-text">${word}<p>${text}</p></div>${mac("Clipboard", h * 0.00142, w * 0.655, h * 0.115)}</div>` });
// As in OddSnap's: the same page on Windows, Linux, and in front a Mac. Same places, and the same size.
const allThree = { w: 2400, h: 1240, shown: 2 / 3, body: wall(2400, 1240) + win("windows-dark-ClipboardLargeWide", 1.325, 70, 70) + win("linux-dark-ClipboardLargeWide", 1.325, 1270, 70) + mac("ClipboardLargeWide", 1.55, 580, 291) };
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
.win { position: absolute; overflow: hidden; background: #202021; filter: drop-shadow(0 0 1px rgb(255 255 255 / .35)) drop-shadow(0 24px 44px rgb(0 0 0 / .4)); }
.win:not([style*=border-radius]) { background: none; }
.win img { position: absolute; left: 0; } .win svg { position: absolute; z-index: 1; top: 0; left: 0; } .win text { fill: #dcdcdd; font: 600 13px Onest; }
.pointer { position: absolute; width: 46px; overflow: visible; fill: #000; stroke: #fff; stroke-width: 1.7; stroke-linejoin: round; paint-order: stroke; filter: drop-shadow(0 4px 8px rgb(0 0 0 / .4)); }
.paper { position: absolute; overflow: hidden; border-radius: 16px; background: #fff; box-shadow: 0 24px 60px rgb(0 0 0 / .3); }
.paper header { padding: 20px 30px; border-bottom: 2px solid #dfe3e8; font-weight: 600; font-size: 26px; }
.paper > div { padding: 34px 48px; }
.paper p + p { margin-top: 22px; }
.caret { display: inline-block; width: 3px; height: 1.15em; margin-left: 3px; vertical-align: -.2em; background: #14171a; }
.was { font: 600 46px/1.3 Georgia, serif; color: ${color("brand-light")}; } .was em { color: ${color("brand-solid")}; text-decoration: underline; }
.keys { position: absolute; display: flex; gap: 12px; }
kbd { display: grid; place-items: center; min-width: 78px; height: 72px; padding-inline: 22px; border-radius: 14px; background: ${color("brand-solid")}; color: #fff; font: 600 32px Onest; box-shadow: 0 0 0 5px #fff, 0 16px 34px rgb(0 0 0 / .28); }
label { display: block; font-size: 25px; color: #59616b; } label + label { margin-top: 24px; }
label span { display: flex; align-items: center; height: 68px; margin-top: 8px; padding-inline: 20px; border: 2px solid #ccd2d9; border-radius: 12px; font-size: 30px; color: #14171a; }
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
    const { w, h, shown = 1, type = "webp", clear, to } = picture, file = path.join(temp, "page.html");
    await writeFile(file, page(picture));
    await ask("Emulation.setDeviceMetricsOverride", { width: w, height: h, deviceScaleFactor: shown, mobile: false });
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

import logo from "../../../assets/logo/logo.path?raw";
import wordmark from "../../../assets/logo/wordmark.svg?raw";

/** The logo's shape, around 256, 256. */
export const LOGO = logo.trim();
const VIEW = /viewBox="([^"]+)"/.exec(wordmark)![1];
const [BURST] = /<path class="burst"[^>]*\/>/.exec(wordmark)!;
const LETTERS = wordmark.slice(wordmark.indexOf(BURST) + BURST.length, wordmark.lastIndexOf("</svg>"));

/** The name, as the family's tool writes it. The logo is its O. Where it "stacks", a copy of the O lands on it now and then. */
export const Name = ({ stacks }: { stacks?: boolean }) => (
  <svg
    className="name" viewBox={VIEW} fill="currentColor" role="img" aria-label="OddClipboard"
    dangerouslySetInnerHTML={{ __html: BURST + LETTERS + (stacks ? BURST.replace('"burst"', '"burst again"') : "") }}
  />
);

/** The logo alone, in the color of the text around it. */
export default function Logo() {
  return (
    <svg className="logo" viewBox="44 50 424 412" fill="currentColor" aria-hidden="true">
      <path fillRule="evenodd" d={LOGO} />
    </svg>
  );
}

import logo from "../../../assets/logo/logo.path?raw";
import name from "../../../assets/logo/wordmark.path?raw";

/** The logo's shape, around 256, 256. */
export const LOGO = logo.trim();
const NAME = name.trim();

/** The name in the letters drawn for it. The logo is its O. */
export const Name = () => (
  <svg className="name" viewBox="-124 -338 2636 436" fill="currentColor" role="img" aria-label="OddClipboard">
    <g transform="translate(-167.4 -390.1) scale(0.932)"><path className="burst" fillRule="evenodd" d={LOGO} /></g>
    <path d={NAME} />
  </svg>
);

/** The logo alone, in the color of the text around it. */
export default function Logo() {
  return (
    <svg className="logo" viewBox="44 50 424 412" fill="currentColor" aria-hidden="true">
      <path fillRule="evenodd" d={LOGO} />
    </svg>
  );
}

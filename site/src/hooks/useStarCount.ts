import { useState, useEffect } from "react";
import numbers from "../data/numbers.json";
import { api } from "../repo";

let stars = numbers.stars;
let asked: Promise<number> | undefined;
/** Asks GitHub once, which answers only so often per hour. */
const ask = () => asked ??= fetch(api)
  .then((res) => res.json())
  .then((data) => (stars = typeof data.stargazers_count === "number" ? data.stargazers_count : stars))
  .catch(() => stars);

/** The saved number is shown until GitHub answers. */
export function useStarCount() {
  const [shown, setShown] = useState(stars);
  useEffect(() => { void ask().then(setShown); }, []);
  return shown;
}

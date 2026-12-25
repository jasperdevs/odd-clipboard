import { useState, useEffect } from "react";
import numbers from "../data/numbers.json";
import { api } from "../repo";

/** The saved number is shown until GitHub answers, which it does only so often per hour. */
export function useStarCount() {
  const [stars, setStars] = useState(numbers.stars);

  useEffect(() => {
    fetch(api)
      .then((res) => res.json())
      .then((data) => {
        if (typeof data.stargazers_count === "number") setStars(data.stargazers_count);
      })
      .catch(() => {});
  }, []);

  return stars;
}

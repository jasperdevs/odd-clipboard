import { useEffect } from "react";
import { useLocation } from "react-router";

export default function ScrollToTop() {
  const { pathname } = useLocation();
  // Or to the part of the page that the address points at.
  useEffect(() => {
    const part = document.getElementById(location.hash.slice(1));
    if (part) part.scrollIntoView();
    else window.scrollTo(0, 0);
  }, [pathname]);
  return null;
}

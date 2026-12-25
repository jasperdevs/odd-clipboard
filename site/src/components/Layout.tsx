import { useEffect, useRef, useState } from "react";
import { Link, NavLink, Outlet, useLocation } from "react-router";
import { DiscordIcon, GitHubIcon } from "./Icons";
import Logo, { Name } from "./Logo";
import { useReleases } from "../hooks/useReleases";
import { useStarCount } from "../hooks/useStarCount";
import { addressIn, blog, isMain, language, languages, linked, t, type Key } from "../i18n";
import { discord, repo, suite } from "../repo";

const titles: Record<string, Key> = { "/features": "nav.features", "/compare": "nav.compare", "/downloads": "nav.downloads", "/blog": "nav.blog", "/donate": "nav.donate", "/privacy": "foot.privacy" };

function Brand() {
  return (
    <Link to="/" className="brand" aria-label={t("nav.home")}>
      <Logo />
      <Name />
    </Link>
  );
}

export default function Layout() {
  const pathname = useLocation().pathname.replace(/(.)\/$/, "$1");
  const stars = useStarCount(), released = useReleases().length > 0;
  const [partOf, family] = linked("foot.suite");
  const main = useRef<HTMLElement>(null);
  const [scrolled, setScrolled] = useState(window.scrollY > 8);

  useEffect(() => {
    const look = () => setScrolled(window.scrollY > 8);
    window.addEventListener("scroll", look, { passive: true });
    return () => window.removeEventListener("scroll", look);
  }, []);

  useEffect(() => {
    if (pathname.startsWith("/blog/")) return; // a post has its own
    const title = titles[pathname];
    document.title = pathname === "/" ? t("meta.title") : `${title ? t(title) : "404"} - OddClipboard`;
  }, [pathname]);

  return (
    <>
      <button type="button" className="skip" onClick={() => main.current?.focus()}>{t("nav.skip")}</button>

      {/* The home page starts with a color that goes all the way up. */}
      <header className={`nav ${pathname === "/" ? "over" : ""} ${scrolled ? "scrolled" : ""}`}>
        <div className="wrap">
          <Brand />
          <nav aria-label={t("nav.primary")}>
            {released && <NavLink to="/downloads/">{t("nav.downloads")}</NavLink>}
            <NavLink to="/donate/">{t("nav.donate")}</NavLink>
            <a href={discord} target="_blank" rel="noopener noreferrer" className="on-wide" aria-label="Discord" title="Discord"><DiscordIcon /></a>
            <a href={repo} target="_blank" rel="noopener noreferrer" aria-label={stars ? `${t("nav.stars")}: ${stars.toLocaleString(language)}` : t("nav.github")}>
              <GitHubIcon />
              <span>{stars ? stars.toLocaleString(language) : "GitHub"}</span>
            </a>
          </nav>
        </div>
      </header>

      <main ref={main} tabIndex={-1}>
        <Outlet />
      </main>

      <footer className="footer">
        <div className="wrap">
          <div>
            <Brand />
            <span>{t("foot.license")}</span>
          </div>
          <div>
            <Link to="/features/">{t("nav.features")}</Link>
            <Link to="/compare/">{t("nav.compare")}</Link>
            <a href={repo} target="_blank" rel="noopener noreferrer">GitHub</a>
            <a href={discord} target="_blank" rel="noopener noreferrer">Discord</a>
            {isMain ? <Link to="/blog/">{t("nav.blog")}</Link> : <a href={blog}>{t("nav.blog")}</a>}
            {released && <a href={`${repo}/releases`} target="_blank" rel="noopener noreferrer">{t("foot.changelog")}</a>}
            <Link to="/privacy/">{t("foot.privacy")}</Link>
            <span>{partOf}<a href={suite}>{family}</a></span>
            {languages.length > 1 && !/^\/blog(\/|$)/.test(pathname) && (
              <select aria-label={t("nav.language")} value={language} onChange={(e) => window.location.assign(addressIn(e.target.value))}>
                {languages.map((item) => <option key={item.code} value={item.code} lang={item.code}>{item.name}</option>)}
              </select>
            )}
          </div>
        </div>
      </footer>
    </>
  );
}

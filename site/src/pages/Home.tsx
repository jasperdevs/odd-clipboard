import { useEffect, useRef, useState } from "react";
import { Link } from "react-router";
import { useReleases } from "../hooks/useReleases";
import Comparison from "../components/Comparison";
import FeatureBrowser from "../components/FeatureBrowser";
import FeaturePicture from "../components/FeaturePicture";
import HeroDemo from "../components/HeroDemo";
import { DownloadIcon, GitHubIcon, systemIcons } from "../components/Icons";
import { Name } from "../components/Logo";
import { BigLogo, FactPicture, OddOneOut, QuestionTiles, Rings, SnapLine } from "../components/Patterns";
import Numbers from "../components/Numbers";
import StickerPile from "../components/StickerPile";
import Yours from "../components/Yours";
import { featureText, highlights } from "../data/features";
import { here, isForThisProcessor, isProgram, systemOf, systems } from "../data/systems";
import { linked, start, t } from "../i18n";
import { repo } from "../repo";

const facts = [1, 2, 3, 4, 5, 6] as const;
const questions = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11] as const;

/** Without an address there is no release yet. */
function GetButtons({ href }: { href?: string }) {
  return (
    <div className="get">
      {href ? <a href={href} className="button primary"><DownloadIcon />{t("home.download")}</a> : <Link to="/downloads/" className="button primary">{t("home.soon")}</Link>}
      <a href={repo} target="_blank" rel="noopener noreferrer" className="button"><GitHubIcon />GitHub</a>
    </div>
  );
}

export default function Home() {
  const releases = useReleases();
  // The page with the downloads is for everybody else: a Mac doesn't say which kind it is, and Linux needs a word of help.
  const installer = here === "Windows" && releases[0]?.assets.find((asset) => systemOf(asset.name) === here && isProgram(asset) && isForThisProcessor(asset.name));
  const download = installer ? installer.browser_download_url : releases.length ? `${start}downloads/` : undefined;
  const [beforeLink, link, afterLink] = linked("about.2");

  const [question, setQuestion] = useState(0);
  const list = useRef<HTMLDivElement>(null);
  const choose = (n: number) => {
    list.current!.querySelectorAll("details").forEach((item, i) => { item.open = i === n - 1 && !item.open; });
    list.current!.children[n - 1].scrollIntoView({ block: "nearest", behavior: "smooth" });
  };

  // Each heading gets selected once, when it is well in view.
  useEffect(() => {
    const moves = matchMedia("(prefers-reduced-motion: no-preference)").matches;
    const letGo = (event: Event) => { (event.currentTarget as HTMLElement).style.width = ""; };
    const watch = new IntersectionObserver((entries) => {
      for (const { isIntersecting, target } of entries) {
        if (!isIntersecting) continue;
        // A heading in two lines is as wide as its column, so it gets the width of its text while it is selected.
        if (moves) {
          const text = document.createRange();
          text.selectNodeContents(target);
          (target as HTMLElement).style.width = `${Math.ceil(text.getBoundingClientRect().width) + 1}px`;
          target.addEventListener("animationend", letGo, { once: true });
        }
        target.classList.add("picked");
        watch.unobserve(target);
      }
    }, { rootMargin: "0px 0px -22% 0px", threshold: 1 });
    document.querySelectorAll(".section > h2, .split h2, .about h2").forEach((heading) => watch.observe(heading));
    return () => watch.disconnect();
  }, []);

  return (
    <>
      <HeroDemo>
        <div className="hero-name"><Name /></div>
        <h1>{t("home.tagline")}</h1>
        <p>{t("home.desc")}</p>
        <GetButtons href={download} />
        <ul className="systems">
          {systems.map((system) => <li key={system}><Link to="/downloads/">{systemIcons[system]}{system}</Link></li>)}
        </ul>
      </HeroDemo>

      <section className="wrap highlights">
        {highlights.map((feature) => (
          <article key={feature.id}>
            <FeaturePicture feature={feature} />
            <div>
              <h2>{featureText(feature, "t")}</h2>
              <p>{featureText(feature, "d")}</p>
            </div>
          </article>
        ))}
        <BigLogo at="start" />
        <BigLogo at="into-features" />
      </section>

      <div className="band">
        <section className="wrap section">
          <h2>{t("home.everything")}</h2>
          <FeatureBrowser />
          <p className="more"><Link to="/features/">{t("home.allFeatures")}</Link></p>
        </section>
      </div>

      <Yours />

      <section className="wrap section">
        <BigLogo at="into-comparison" />
        <h2>{t("home.good")}</h2>
        <dl className="facts">
          {facts.map((n) => (
            <div key={n}>
              <FactPicture of={n} />
              <dt>{t(`fact.${n}.t`)}</dt>
              <dd>{t(`fact.${n}.d`)}</dd>
            </div>
          ))}
        </dl>
      </section>

      <SnapLine />

      <div className="band">
        <section className="wrap section">
          <BigLogo at="into-about" />
          <h2>{t("home.compare")}</h2>
          <Comparison />
          <p className="quiet">{t("home.compareNote")}</p>
          <p className="more"><Link to="/compare/">{t("home.compareMore")}</Link></p>
        </section>
      </div>

      <section className="wrap section about">
        <div>
          <h2>{t("about.t")}</h2>
          <p>{t("about.1")}</p>
          <p>{beforeLink}<a href="https://getoddsnap.com/">{link}</a>{afterLink}</p>
          <Numbers releases={releases} />
        </div>
        <OddOneOut />
      </section>

      <section className="wrap section split">
        <div>
          <h2>{t("home.questions")}</h2>
          <QuestionTiles open={question} choose={choose} />
        </div>
        <div ref={list} className="questions">
          {questions.map((n) => (
            <details key={n} onToggle={(e) => { const { open } = e.currentTarget; setQuestion((now) => (open ? n : now === n ? 0 : now)); }}>
              <summary>{t(`q.${n}.q`)}</summary>
              <p>{t(`q.${n}.a`)}</p>
            </details>
          ))}
        </div>
      </section>

      <section className="last on-blue selected">
        <Rings />
        <StickerPile />
        <div>
          <h2>{t("home.last")}</h2>
          <GetButtons href={download} />
        </div>
      </section>
    </>
  );
}

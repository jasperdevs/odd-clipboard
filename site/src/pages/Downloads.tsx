import { useState } from "react";
import { PageHeader } from "../components/Page";
import { AboutSystems } from "../components/Systems";
import { GitHubIcon } from "../components/Icons";
import ReleaseCard from "../components/ReleaseCard";
import { isProgram, warnings } from "../data/systems";
import { useReleases } from "../hooks/useReleases";
import { t } from "../i18n";
import { repo } from "../repo";

const PAGE_SIZE = 5;

export default function Downloads() {
  const releases = useReleases();
  const [shown, setShown] = useState(1);
  const withPrograms = releases.filter((release) => release.assets.some(isProgram));

  return (
    <div className="wrap">
      <PageHeader pattern="downloads" title={t("nav.downloads")}>{t(withPrograms.length ? "dl.intro" : "dl.introSoon")}</PageHeader>
      <img className="all-three" src={`${import.meta.env.BASE_URL}assets/site/all-three.webp`} alt={t("dl.three")} width={2400} height={1240} fetchPriority="high" decoding="async" />

      {withPrograms.length === 0 ? (
        <section className="release">
          <h2>{t("dl.soon")}</h2>
          <p>{t("dl.soon.d")}</p>
          <p>{t("dl.hear")}</p>
          <a href={repo} target="_blank" rel="noopener noreferrer" className="button"><GitHubIcon />{t("dl.watch")}</a>
        </section>
      ) : (
        withPrograms.slice(0, shown).map((release, i) => <ReleaseCard key={release.id} release={release} latest={i === 0} />)
      )}

      {withPrograms.length > shown && (
        <button type="button" className="button" onClick={() => setShown((n) => n + PAGE_SIZE)}>{t(shown === 1 ? "dl.older" : "dl.more")}</button>
      )}

      {warnings.length > 0 && (
        <section className="after">
          <h2>{t("dl.warning")}</h2>
          {warnings.map((key) => <p key={key}>{t(key)}</p>)}
        </section>
      )}
      <section className="after">
        <h2>{t("dl.where")}</h2>
        <AboutSystems />
      </section>
    </div>
  );
}

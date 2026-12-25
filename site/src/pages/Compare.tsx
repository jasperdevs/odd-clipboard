import Comparison from "../components/Comparison";
import { PageHeader } from "../components/Page";
import data from "../data/comparison.json";
import { useReleases } from "../hooks/useReleases";
import { linked, t } from "../i18n";
import { repo } from "../repo";

const others = ["windows", "ditto", "copyq", "maccy", "paste"] as const;

export default function Compare() {
  const ready = useReleases().length > 0;
  const [before, link, after] = linked("cp.wrong");
  return (
    <div className="wrap">
      <PageHeader pattern="compare" title={t("nav.compare")}>{t("cp.intro")}</PageHeader>
      <Comparison />
      <p className="quiet">{t("home.compareNote")}</p>
      <section className="after">
        <h2>{t("cp.who")}</h2>
        <dl className="who">
          <div><dt>{t("cp.odd")}</dt><dd>{t(ready ? "cp.oddReady.d" : "cp.odd.d")}</dd></div>
          {others.map((app) => <div key={app}><dt>{t(`cp.${app}`)}</dt><dd>{t(`cp.${app}.d`)}</dd></div>)}
        </dl>
      </section>
      <section className="after">
        <h2>{t("cp.sources")}</h2>
        <ul className="source-list">
          {(data.sources as [string, [string, string][]][]).map(([app, pages]) => (
            <li key={app}><b>{app}</b>{pages.map(([name, url]) => <a key={url} href={url} target="_blank" rel="noopener noreferrer">{name}</a>)}</li>
          ))}
        </ul>
        <p>{before}<a href={`${repo}/issues`} target="_blank" rel="noopener noreferrer">{link}</a>{after}</p>
      </section>
    </div>
  );
}

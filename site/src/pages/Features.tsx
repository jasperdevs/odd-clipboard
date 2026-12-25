import FeaturePicture from "../components/FeaturePicture";
import { PageHeader } from "../components/Page";
import { AboutSystems } from "../components/Systems";
import { featureGroups, featureText } from "../data/features";
import { here } from "../data/systems";
import { t, type Key } from "../i18n";

const shortcuts: [string, Key][] = [
  ["Enter", "k.enter"], ["Shift+Enter", "k.plain"], ["Alt+Enter", "k.stay"], ["Ctrl+Enter", "k.copy"], ["Ctrl+1–9", "k.newest"], ["Ctrl+Space", "k.mark"], ["Space", "k.preview"], ["Ctrl+P", "k.pin"], ["Ctrl+E", "k.edit"],
  ["Ctrl+S", "k.snippet"], ["Ctrl+N", "k.new"], ["Ctrl+O", "k.open"], ["Delete", "k.delete"], ["Ctrl+Z", "k.undo"], ["Ctrl+Tab", "k.filter"], ["Ctrl+F", "k.only"], ["Ctrl+,", "k.settings"], ["Esc", "k.close"],
];
const written = (keys: string) => (here === "Mac" ? keys.replace("Ctrl", "⌘") : keys).split("+");

export default function Features() {
  return (
    <div className="wrap">
      <PageHeader pattern="features" title={t("nav.features")}>{t("ft.intro")}</PageHeader>
      {featureGroups.map((group) => (
        <section key={group.name} className="after">
          <h2>{t(group.name)}</h2>
          <div className="cards">
            {group.features.map((feature) => (
              <article key={feature.id}>
                <FeaturePicture feature={feature} />
                <div>
                  <h3>{featureText(feature, "t")}</h3>
                  <p>{featureText(feature, "d")}</p>
                </div>
              </article>
            ))}
          </div>
        </section>
      ))}
      <section className="after">
        <h2>{t("ft.keys")}</h2>
        <p>{t("ft.keysNote")}</p>
        <dl className="shortcuts">
          {shortcuts.map(([keys, name]) => (
            <div key={name}><dt>{t(name)}</dt><dd className="press" dir="ltr">{written(keys).map((key) => <kbd key={key}>{key}</kbd>)}</dd></div>
          ))}
        </dl>
      </section>
      <section id="systems" className="after">
        <h2>{t("ft.systems")}</h2>
        <AboutSystems />
      </section>
    </div>
  );
}

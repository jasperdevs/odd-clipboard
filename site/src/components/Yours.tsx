import FeaturePicture from "./FeaturePicture";
import { featureText, features } from "../data/features";
import { language, t, type Key } from "../i18n";

// What it does before anyone changes anything, from the app's own settings.
const amounts: [string, Key][] = [
  [(1000).toLocaleString(language), "yours.copies"], [(90).toLocaleString(language), "yours.days"],
  [t("yours.mb", { n: 512 }), "yours.space"], [t("yours.min", { n: 10 }), "yours.secrets"],
];

/** What you can change about it. */
export default function Yours() {
  return (
    <section id="yours" className="wrap section yours">
      <h2>{t("g.yours")}</h2>
      <p className="lead">{t("yours.d")}</p>
      <dl className="amounts">
        {amounts.map(([amount, name]) => <div key={name}><dt>{t(name)}</dt><dd>{amount}</dd></div>)}
      </dl>
      <div className="cards">
        {["limits", "shortcuts", "leave-out", "looks"].map((id) => (
          <article key={id}>
            <FeaturePicture feature={features[id]} />
            <div>
              <h3>{featureText(features[id], "t")}</h3>
              <p>{featureText(features[id], "d")}</p>
            </div>
          </article>
        ))}
      </div>
    </section>
  );
}

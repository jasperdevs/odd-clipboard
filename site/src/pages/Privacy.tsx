import { PageHeader } from "../components/Page";
import { language, linked, t, type Key } from "../i18n";
import { repo } from "../repo";

const updatedAt = new Date(2026, 11, 25);

// Each section's paragraphs. The contact one has a link.
const sections: [Key, Key[]][] = [
  ["pv.collect.t", ["pv.collect.1", "pv.collect.2"]],
  ["pv.history.t", ["pv.history.1", "pv.history.2"]],
  ["pv.encrypted.t", ["pv.encrypted.1", "pv.encrypted.2"]],
  ["pv.secrets.t", ["pv.secrets.1", "pv.secrets.2"]],
  ["pv.share.t", ["pv.share.1"]],
  ["pv.ocr.t", ["pv.ocr.1"]],
  ["pv.updates.t", ["pv.updates.1"]],
  ["pv.children.t", ["pv.children.1"]],
  ["pv.changes.t", ["pv.changes.1"]],
];

export default function Privacy() {
  const [beforeLink, link, afterLink] = linked("pv.contact.1");

  return (
    <div className="wrap prose">
      <PageHeader pattern="privacy" title={t("foot.privacy")}>{t("pv.intro")}</PageHeader>

      <p className="quiet">
        {t("pv.updated", { date: updatedAt.toLocaleDateString(language, { year: "numeric", month: "long", day: "numeric" }) })}
      </p>

      {sections.map(([title, paragraphs]) => (
        <section key={title}>
          <h2>{t(title)}</h2>
          {paragraphs.map((paragraph) => (
            <p key={paragraph}>{t(paragraph)}</p>
          ))}
        </section>
      ))}

      <section>
        <h2>{t("pv.contact.t")}</h2>
        <p>
          {beforeLink}
          <a href={repo} target="_blank" rel="noopener noreferrer">{link}</a>
          {afterLink}
        </p>
      </section>
    </div>
  );
}

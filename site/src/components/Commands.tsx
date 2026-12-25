import { useEffect, useState } from "react";
import { commands } from "../data/commands";
import { t } from "../i18n";
import { repo } from "../repo";

/** Commands to copy, from data/commands.ts. Without any there is nothing here. */
export default function Commands() {
  const [copied, setCopied] = useState("");
  useEffect(() => {
    if (!copied) return;
    const over = setTimeout(() => setCopied(""), 1400);
    return () => clearTimeout(over);
  }, [copied]);
  if (!commands.length) return null;
  const copy = (line: string) => navigator.clipboard.writeText(line).then(() => setCopied(line), () => {});
  return (
    <section id="commands" className="wrap section">
      <h2>{t("cmd.t")}</h2>
      <p className="commands-lead">{t("cmd.p")}</p>
      <div className="commands on-color">
        <ul>
          {commands.map(({ what, line }) => (
            <li key={line}>
              <span>{what}</span>
              <code dir="ltr" tabIndex={0}>{line}</code>
              <button type="button" className="button" onClick={() => copy(line)} aria-label={`${t("cmd.copy")}: ${line}`}><span aria-live="polite">{t(copied === line ? "cmd.copied" : "cmd.copy")}</span></button>
            </li>
          ))}
        </ul>
        <a href={`${repo}/blob/main/docs/COMMANDS.md`}>{t("cmd.all")}</a>
      </div>
    </section>
  );
}

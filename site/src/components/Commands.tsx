import { useEffect, useState } from "react";
import { commands } from "../data/commands";
import { t } from "../i18n";

function CopyButton({ text, about }: { text: string; about: string }) {
  const [copied, setCopied] = useState(0);
  useEffect(() => {
    if (!copied) return;
    const over = setTimeout(() => setCopied(0), 1800);
    return () => clearTimeout(over);
  }, [copied]);
  const copy = () => navigator.clipboard.writeText(text).then(() => setCopied((n) => n + 1), () => {});
  return (
    <button type="button" className="button" onClick={copy} aria-label={`${t("cmd.copy")}: ${about}`}>
      <svg key={copied} className={copied ? "copied" : undefined} width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
        <path d="M16 20H6a2 2 0 0 1-2-2V8" /><rect className="top" x="8" y="4" width="12" height="12" rx="2" />
      </svg>
      <span aria-live="polite">{t(copied ? "cmd.copied" : "cmd.copy")}</span>
    </button>
  );
}

/** Commands to copy, from data/commands.ts. Without any there is nothing here. */
export default function Commands() {
  if (!commands.length) return null;
  return (
    <section id="commands" className="wrap section">
      <h2>{t("cmd.t")}</h2>
      <ul className="commands">
        {commands.map(({ what, says, command }) => (
          <li key={command}>
            <div>
              <h3>{what}</h3>
              <p>{says}</p>
            </div>
            <code dir="ltr" tabIndex={0}>{command}</code>
            <CopyButton text={command} about={what} />
          </li>
        ))}
      </ul>
    </section>
  );
}

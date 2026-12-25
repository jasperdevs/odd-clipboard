import type { ReactNode } from "react";
import { t } from "../i18n";

/** A "?" that says where numbers are from. */
export default function Where({ children }: { children: ReactNode }) {
  return (
    <details className="where">
      <summary aria-label={t("s.where")} title={t("s.where")}>?</summary>
      <p>{children}</p>
    </details>
  );
}

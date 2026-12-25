import { openKeys } from "../data/systems";
import { t } from "../i18n";

export const Keys = ({ keys }: { keys: string[] }) => <span className="keys" dir="ltr">{keys.map((key) => <kbd key={key}>{key}</kbd>)}</span>;

/** How the app works, in three steps. */
export default function HowTo() {
  return (
    <ol className="how-to">
      <li><Keys keys={openKeys} />{t("h.1")}</li>
      <li><span className="keys"><i /></span>{t("h.2")}</li>
      <li><Keys keys={["Enter"]} />{t("h.3")}</li>
    </ol>
  );
}

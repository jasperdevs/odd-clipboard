import { limits, systems } from "../data/systems";
import { t } from "../i18n";
import { systemIcons } from "./Icons";

/** What works on which system, and what doesn't. */
export const AboutSystems = () => (
  <div className="about-systems">
    {systems.map((system) => (
      <section key={system}>
        <h3>{systemIcons[system]}{system}</h3>
        {limits[system].map((key) => <p key={key}>{t(key)}</p>)}
      </section>
    ))}
  </div>
);

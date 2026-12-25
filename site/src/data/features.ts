import { t, type Key } from "../i18n";

/** Each has a picture with its id as the name. scripts/make-pictures.mjs makes them. */
export type Feature = { id: string };

const group = (name: Key, ...ids: string[]) => ({ name, features: ids.map((id): Feature => ({ id })) });

export const featureGroups = [
  group("g.find", "open", "search", "words", "kinds", "preview"),
  group("g.paste", "paste", "newest", "plain", "several", "queue"),
  group("g.change", "edit", "change", "snippets", "blanks", "rules", "links"),
  group("g.keep", "everything", "pin", "groups", "share", "import", "delete"),
  group("g.private", "encrypted", "secrets", "leave-out", "pause"),
  group("g.yours", "looks", "shortcuts", "limits", "keyboard"),
];

/** All of them, by name. */
export const features = Object.fromEntries(featureGroups.flatMap((item) => item.features).map((feature) => [feature.id, feature]));

export const highlights = ["search", "secrets", "several", "snippets", "words"].map((id) => features[id]);

/** A feature's title (t) or description (d). */
export const featureText = (feature: Feature, part: "t" | "d") => t(`f.${feature.id}.${part}` as Key);

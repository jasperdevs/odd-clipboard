import { useState, useEffect } from "react";
import saved from "../data/releases.json";
import numbers from "../data/numbers.json";
import { isProgram } from "../data/systems";
import { api } from "../repo";

export interface ReleaseAsset {
  name: string;
  browser_download_url: string;
  size: number;
  /** Only from GitHub itself. */
  download_count?: number;
}

export interface Release {
  id: number;
  tag_name: string;
  published_at: string;
  body: string;
  html_url: string;
  assets: ReleaseAsset[];
  /** Only from GitHub itself. */
  draft?: boolean;
  prerelease?: boolean;
}

/** Those with something to download. Until there is one, the whole site says that OddClipboard is in the works. */
const ready = (releases: Release[]) => releases.filter((release) => !release.draft && !release.prerelease && release.assets.some(isProgram));

let known = ready(saved);
let asked: Promise<Release[]> | undefined;
/** Asks GitHub once for all parts of the site. It answers each visitor only so often per hour: then these are the ones saved with the website. */
const ask = () => asked ??= fetch(`${api}/releases?per_page=20`, { signal: AbortSignal.timeout(4000) })
  .then((res) => res.json())
  .then((data) => {
    const found = Array.isArray(data) ? ready(data as Release[]) : [];
    return known = found.length ? found : known;
  })
  .catch(() => known);

/** The releases on GitHub, the newest first. */
export function useReleases() {
  const [releases, setReleases] = useState(known);
  useEffect(() => { void ask().then(setReleases); }, []);
  return releases;
}

/** How often OddClipboard was downloaded: the saved number, and what the newest releases gained since. */
export function downloadsOf(releases: Release[]) {
  const before: Record<string, number | undefined> = numbers.newest;
  return releases.reduce((total, { tag_name, assets }) => {
    const now = assets.reduce((sum, { name, download_count = 0 }) => sum + (/\.(exe|zip|dmg|AppImage)$/i.test(name) ? download_count : 0), 0);
    return total + Math.max(0, now - (before[tag_name] ?? 0));
  }, numbers.downloads);
}

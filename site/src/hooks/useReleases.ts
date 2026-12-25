import { useState, useEffect } from "react";
import saved from "../data/releases.json";
import numbers from "../data/numbers.json";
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

/** The releases on GitHub. It answers each visitor only so often per hour: then these are the ones saved with the website. */
export function useReleases() {
  const [releases, setReleases] = useState<Release[]>(saved);

  useEffect(() => {
    fetch(`${api}/releases?per_page=20`, { signal: AbortSignal.timeout(4000) })
      .then((res) => res.json())
      .then((data) => {
        const ready = Array.isArray(data) ? (data as Release[]).filter((release) => !release.draft && !release.prerelease) : [];
        if (ready.length) setReleases(ready);
      })
      .catch(() => {});
  }, []);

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

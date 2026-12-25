import type { ReactNode } from "react";
import { featureText, type Feature } from "../data/features";

export const pictureOf = (feature: Feature) => `${import.meta.env.BASE_URL}assets/site/${feature.id}.webp`;

export default function FeaturePicture({ feature, onLoad, children }: { feature: Feature; onLoad?: () => void; children?: ReactNode }) {
  return (
    <div className="picture">
      <img src={pictureOf(feature)} alt={featureText(feature, "t")} width={1200} height={800} loading="lazy" decoding="async" onLoad={onLoad} />
      {children}
    </div>
  );
}

import { LOGO } from "./Logo";

function sticker(size: number, color: string, logo: string) {
  const canvas = document.createElement("canvas");
  canvas.width = canvas.height = size;
  const g = canvas.getContext("2d")!;
  g.beginPath();
  g.roundRect(1, 1, size - 2, size - 2, size * 0.2266);
  g.fillStyle = color;
  g.fill();
  g.setTransform(size / 512, 0, 0, size / 512, 0, 0);
  g.fillStyle = logo;
  g.fill(new Path2D(LOGO), "evenodd");
  return canvas;
}

/** The logo as a tile this many pixels wide, in three shades of the color, so that each stands out from those around it. */
export function makeStickers(size: number) {
  const style = getComputedStyle(document.documentElement);
  const [solid, light, soft, white] = ["solid", "light", "soft", "white"].map((name) => style.getPropertyValue(`--brand-${name}`));
  return [sticker(size, white, solid), sticker(size, soft, solid), sticker(size, light, white)];
}

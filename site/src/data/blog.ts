import posts from "virtual:posts";

export type About = { slug: string; title: string; description: string; date: string; updated: string; group: string; picture: string; minutes: number };
export type Text = { html: string };

export { posts };
export const groups = ["Guides", "Comparisons"];

const texts = import.meta.glob<{ default: Text }>("../blog/*.md");
export const textOf = async (slug: string) => (await texts[`../blog/${slug}.md`]()).default;

export const dateText = (date: string) => new Date(`${date}T12:00:00Z`).toLocaleDateString("en-US", { year: "numeric", month: "long", day: "numeric", timeZone: "UTC" });
export const pictureOf = (post: About) => `${import.meta.env.BASE_URL}assets/site/${post.picture}.webp`;

/** The ones to read next: those of the same group first, and always the same three for a post. */
export function nextTo(post: About) {
  const at = posts.indexOf(post);
  const others = [...posts.slice(at + 1), ...posts.slice(0, at)];
  return [...others.filter((item) => item.group === post.group), ...others.filter((item) => item.group !== post.group)].slice(0, 3);
}

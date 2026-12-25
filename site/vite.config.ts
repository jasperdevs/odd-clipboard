import { defineConfig, type Plugin } from "vite";
import react from "@vitejs/plugin-react";
import path from "path";
import { readFile } from "node:fs/promises";
import { blogDir, readPost, readPosts } from "./scripts/blog.mjs";
import config from "./site.config.json";
import en from "./src/i18n/en.json";

/** Fills in what index.html says in {braces}: the address of the site, and its texts. */
const head: Plugin = {
  name: "head",
  transformIndexHtml: {
    order: "pre",
    handler: (html) => html.replace(/\{site\}/g, config.address).replace(/\{(meta\.\w+)\}/g, (_: string, key: string) => en[key as keyof typeof en]),
  },
};

/** A post is a module with its text as HTML, and "virtual:posts" lists all of them without their texts. */
const blog: Plugin = {
  name: "blog",
  resolveId: (id) => (id === "virtual:posts" ? "\0posts" : undefined),
  async load(id) {
    if (id === "\0posts") return `export default ${JSON.stringify((await readPosts()).map((post) => post.about))}`;
    if (!id.endsWith(".md")) return;
    this.addWatchFile(id);
    const { html } = readPost(path.basename(id, ".md"), await readFile(id, "utf8"));
    return `export default ${JSON.stringify({ html })}`;
  },
  hotUpdate({ file, server }) {
    if (!path.resolve(file).startsWith(blogDir)) return;
    const list = server.moduleGraph.getModuleById("\0posts");
    if (list) server.moduleGraph.invalidateModule(list);
    this.environment.hot.send({ type: "full-reload" });
  },
};

export default defineConfig({
  plugins: [head, blog, react()],
  // Where the site is on its address. Only site.config.json has to change for another one.
  base: new URL(config.address).pathname,
  server: { fs: { allow: [".."] } }, // the logo is in the folder above
  resolve: {
    alias: {
      "@": path.resolve(__dirname, "./src"),
    },
  },
  build: {
    rollupOptions: {
      output: {
        manualChunks(id) {
          if (!id.includes("node_modules")) return;
          if (id.includes("react") || id.includes("react-dom") || id.includes("react-router")) {
            return "react";
          }
          return "vendor";
        },
      },
    },
  },
});

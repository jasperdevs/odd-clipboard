import type { ReactNode } from "react";
import { Backdrop, HeaderPicture, type HeaderPattern } from "./Patterns";

const backdrops = { features: "low", compare: "left", downloads: "low", donate: "left", privacy: "high", missing: "low" } as const;

export function PageHeader({ title, pattern, action, children }: { title: string; pattern: HeaderPattern; action?: ReactNode; children: ReactNode }) {
  return (
    <header className="page-header">
      <Backdrop of={backdrops[pattern]} />
      <div>
        <h1 className={pattern === "missing" ? "big-word" : undefined}>{title}</h1>
        <p>{children}</p>
        {action}
      </div>
      <HeaderPicture of={pattern} />
    </header>
  );
}

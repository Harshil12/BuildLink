import Link from "next/link";
import type { ReactNode } from "react";
export function InformationPage({ eyebrow, title, children }: { eyebrow: string; title: string; children: ReactNode }) {
  return <main className="shell information-page">
    <header className="discovery-header"><Link className="wordmark" href="/">Build<span>Link</span></Link><Link href="/">Home</Link></header>
    <article><p className="eyebrow">{eyebrow}</p><h1>{title}</h1><div className="information-content">{children}</div></article>
  </main>;
}

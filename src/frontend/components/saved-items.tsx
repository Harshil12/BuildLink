"use client";
import { useEffect, useState } from "react";
import Link from "next/link";

type Item = { id: string; name: string; city: string };
type Page = { items: Item[]; page: number; pageSize: number; total: number };
type Kind = "jobs" | "professionals" | "companies";

function SavedGroup({ title, kind }: { title: string; kind: Kind }) {
  const [page, setPage] = useState(1);
  const [revision, setRevision] = useState(0);
  const [data, setData] = useState<Page | null>(null);
  const [message, setMessage] = useState("Loading saved items…");
  useEffect(() => {
    const controller = new AbortController();
    fetch(`/api/v1/saved/${kind}/page?page=${page}`, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setData(await response.json() as Page); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) { setData(null); setMessage("Unable to load saved items. Sign in and try again."); } });
    return () => controller.abort();
  }, [kind, page, revision]);
  async function remove(id: string) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch(`/api/v1/saved/${kind}/${id}`, { method: "DELETE", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (!response.ok) throw new Error();
      setRevision(value => value + 1); setMessage("Removed from saved items.");
    } catch { setMessage("Unable to remove this item."); }
  }
  return <section><h2>{title}</h2><p role="status" aria-live="polite">{message}</p>{data && <>
    {data.items.length === 0 && <p>{data.total ? "No items on this page. Use Previous to see earlier items." : "Nothing saved yet."}</p>}
    {data.items.map(item => <article key={item.id} className="discovery-result"><h3><Link href={`/${kind}/${item.id}`}>{item.name}</Link></h3><p>{item.city}</p>
      <button type="button" className="button button-quiet" onClick={() => void remove(item.id)}>Remove</button></article>)}
    <nav aria-label={`Saved ${title.toLowerCase()} pages`}><button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button> <span>Page {page} · {data.total} items</span> <button type="button" disabled={page * data.pageSize >= data.total} onClick={() => setPage(value => value + 1)}>Next</button></nav>
  </>}</section>;
}

export function SavedItems() {
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Your account</p><h1>Saved items</h1>
      <SavedGroup title="Jobs" kind="jobs" /><SavedGroup title="Professionals" kind="professionals" /><SavedGroup title="Companies" kind="companies" />
    </section></main>;
}

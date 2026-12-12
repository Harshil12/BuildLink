"use client";
import { useEffect, useState } from "react";

type Entry = { kind: string; title: string; organisation: string; description: string; startYear: number | null; endYear: number | null };
type Result = { items: Entry[]; total: number; pageSize: number };

export function SharedProfileEntries({ endpoint }: { endpoint: string }) {
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<Result | null>(null);
  const [message, setMessage] = useState("Loading profile details…");
  useEffect(() => {
    const controller = new AbortController();
    fetch(`${endpoint}/entries/page?page=${page}`, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setResult(await response.json() as Result); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) { setResult(null); setMessage("Profile details are unavailable or sharing has stopped."); } });
    return () => controller.abort();
  }, [endpoint, page]);
  return <section aria-label="Shared profile details"><p role="status" aria-live="polite">{message}</p>{result && <>
    {result.items.length === 0 && <p>No profile details on this page.</p>}
    {result.items.map((entry, index) => <article key={entry.kind + entry.title + index}><h4>{entry.kind}: {entry.title}</h4><p>{entry.organisation}{entry.startYear ? " · " + entry.startYear : ""}{entry.endYear ? "–" + entry.endYear : ""}</p><p className="profile-biography">{entry.description}</p></article>)}
    <nav aria-label="Shared profile detail pages"><button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button> <span>Page {page} · {result.total} details</span> <button type="button" disabled={page * result.pageSize >= result.total} onClick={() => setPage(value => value + 1)}>Next</button></nav>
  </>}</section>;
}

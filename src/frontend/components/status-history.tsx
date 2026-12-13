"use client";
import { useState } from "react";

type HistoryItem = { status: string; changedAtUtc: string };
export function StatusHistory({ endpoint }: { endpoint: string }) {
  const [items, setItems] = useState<HistoryItem[] | null>(null);
  const [message, setMessage] = useState("");
  async function load() {
    setMessage("Loading history…");
    try {
      const response = await fetch(endpoint, { cache: "no-store" });
      if (!response.ok) throw new Error();
      setItems(await response.json() as HistoryItem[]); setMessage("");
    } catch { setItems(null); setMessage("Unable to load history. Please try again."); }
  }
  return <section aria-label="Status history"><button type="button" className="button button-quiet" onClick={() => void load()}>{items ? "Refresh history" : "View history"}</button>
    <p role="status" aria-live="polite">{message}</p>
    {items && (items.length === 0 ? <p>No status changes.</p> : <ol>{items.map((item, index) => <li key={item.changedAtUtc + item.status + index}>{item.status} · <time dateTime={item.changedAtUtc}>{new Date(item.changedAtUtc).toLocaleString()}</time></li>)}</ol>)}
  </section>;
}

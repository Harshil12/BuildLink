"use client";
import { useEffect, useState } from "react";
import { VerificationHistory } from "./verification-history";
import { AdminVerificationDocuments } from "./admin-verification-documents";
import { AdminVerificationHold } from "./admin-verification-hold";
type Item = { id: string; userId: string | null; type: string; status: string; registrationNumber: string; version: string; retentionHeld: boolean };
type Page = { items: Item[]; page: number; pageSize: number; total: number };
export function AdminVerificationHistory() {
  const [status, setStatus] = useState("");
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<Page | null>(null);
  const [message, setMessage] = useState("Loading reviewed requests…");
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    const params = new URLSearchParams({ page: String(page) }); if (status) params.set("status", status);
    fetch("/api/v1/admin/verification-requests/history/page?" + params, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setResult(await response.json() as Page); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) { setResult(null); setMessage("Unable to load reviewed requests."); } });
    return () => controller.abort();
  }, [page, status, revision]);
  return <section><h2>Verification review history</h2><label>Status<select value={status} onChange={event => { setStatus(event.target.value); setPage(1); }}>
    <option value="">All reviewed</option><option>Approved</option><option>Rejected</option><option>Revoked</option></select></label>
    <button type="button" className="button button-quiet" onClick={() => setRevision(value => value + 1)}>Refresh reviewed requests</button>
    <p role="status" aria-live="polite">{message}</p>{result && <>{result.items.length === 0 && <p>No reviewed requests.</p>}
      {result.items.map(item => <article className="discovery-result" key={item.id}><p>{item.type} · {item.status} · User {item.userId ?? "Former submitter"}</p>
        {item.registrationNumber && <p>Registration: {item.registrationNumber}</p>}<VerificationHistory requestId={item.id} admin /><AdminVerificationHold requestId={item.id} version={item.version} held={item.retentionHeld} onUpdated={() => setRevision(value => value + 1)} /><AdminVerificationDocuments requestId={item.id} removalVersion={!item.retentionHeld && (item.status === "Rejected" || item.status === "Revoked") ? item.version : undefined} onRemoved={() => setRevision(value => value + 1)} /></article>)}
      <nav className="pagination" aria-label="Verification history pages">{page > 1 && <button type="button" onClick={() => setPage(value => value - 1)}>Previous</button>}
        {page * result.pageSize < result.total && <button type="button" onClick={() => setPage(value => value + 1)}>Next</button>}</nav></>}
  </section>;
}

"use client";
import { useEffect, useState } from "react";
type Audit = { id: string; actorUserId: string; action: string; resourceType: string; resourceId: string; detail: string; createdAtUtc: string };
type AuditPage = { items: Audit[]; page: number; pageSize: number; total: number };
export function AdminAudit() {
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<AuditPage | null>(null);
  const [message, setMessage] = useState("Loading audit records…");
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/admin/audit-logs?page=" + page, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setResult(await response.json() as AuditPage); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) { setResult(null); setMessage("Unable to load audit records."); } });
    return () => controller.abort();
  }, [page, revision]);
  return <section><h2>Audit records</h2><button type="button" className="button button-quiet" onClick={() => setRevision(value => value + 1)}>Refresh audit records</button><p role="status" aria-live="polite">{message}</p>
    {result && <>{result.items.length === 0 && <p>No audit records.</p>}{result.items.map(entry => <article className="discovery-result" key={entry.id}>
      <p>{entry.action} · {entry.resourceType}</p><p>{entry.resourceId} · {new Date(entry.createdAtUtc).toLocaleString()}</p><p>Actor: {entry.actorUserId}</p>{entry.detail && <p>{entry.detail}</p>}</article>)}
      <nav className="pagination" aria-label="Audit record pages">{page > 1 && <button type="button" onClick={() => setPage(value => value - 1)}>Previous</button>}
        {page * result.pageSize < result.total && <button type="button" onClick={() => setPage(value => value + 1)}>Next</button>}</nav></>}
  </section>;
}

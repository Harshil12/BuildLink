"use client";
import { useEffect, useState, type FormEvent } from "react";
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
  async function redact(event: FormEvent<HTMLFormElement>, item: Item) {
    event.preventDefault(); const form = new FormData(event.currentTarget);
    if (form.get("confirmation") !== "REDACT") { setMessage("Type REDACT to confirm removal of the registration number."); return; }
    try {
      const tokenResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" }); if (!tokenResponse.ok) throw new Error();
      const token = await tokenResponse.json() as { token: string };
      const response = await fetch(`/api/v1/admin/verification-requests/${item.id}/registration-redaction`, { method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": token.token }, body: JSON.stringify({ version: item.version, confirmation: form.get("confirmation"), reason: form.get("reason") }) });
      if (response.status === 409) { setMessage("The request changed, is held, or can no longer be redacted. Refresh and review it."); return; }
      if (!response.ok) throw new Error();
      setMessage("Registration number removed from this request."); setRevision(value => value + 1);
    } catch { setMessage("Unable to remove the registration number. Please try again."); }
  }
  useEffect(() => {
    const controller = new AbortController();
    const params = new URLSearchParams({ page: String(page) }); if (status) params.set("status", status);
    fetch("/api/v1/admin/verification-requests/history/page?" + params, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setResult(await response.json() as Page); setMessage(current => current === "Loading reviewed requests…" ? "" : current); })
      .catch(() => { if (!controller.signal.aborted) { setResult(null); setMessage("Unable to load reviewed requests."); } });
    return () => controller.abort();
  }, [page, status, revision]);
  return <section><h2>Verification review history</h2><label>Status<select value={status} onChange={event => { setStatus(event.target.value); setPage(1); }}>
    <option value="">All reviewed</option><option>Approved</option><option>Rejected</option><option>Revoked</option></select></label>
    <button type="button" className="button button-quiet" onClick={() => setRevision(value => value + 1)}>Refresh reviewed requests</button>
    <p role="status" aria-live="polite">{message}</p>{result && <>{result.items.length === 0 && <p>No reviewed requests.</p>}
      {result.items.map(item => <article className="discovery-result" key={item.id}><p>{item.type} · {item.status} · User {item.userId ?? "Former submitter"}</p>
        {item.registrationNumber && <p>Registration: {item.registrationNumber}</p>}
        {item.registrationNumber && !item.retentionHeld && (item.status === "Rejected" || item.status === "Revoked") && <details><summary>Remove registration number</summary><p>This removes the number from this request. It does not remove copies in evidence, decision notes or backups.</p><form className="account-form" onSubmit={event => void redact(event, item)}><label>Reason<textarea name="reason" required maxLength={1000} /></label><label>Type REDACT to confirm<input name="confirmation" required autoComplete="off" /></label><button className="button button-quiet">Remove registration number</button></form></details>}
        <VerificationHistory requestId={item.id} admin /><AdminVerificationHold requestId={item.id} version={item.version} held={item.retentionHeld} onUpdated={() => setRevision(value => value + 1)} /><AdminVerificationDocuments requestId={item.id} removalVersion={!item.retentionHeld && (item.status === "Rejected" || item.status === "Revoked") ? item.version : undefined} onRemoved={() => setRevision(value => value + 1)} /></article>)}
      <nav className="pagination" aria-label="Verification history pages">{page > 1 && <button type="button" onClick={() => setPage(value => value - 1)}>Previous</button>}
        {page * result.pageSize < result.total && <button type="button" onClick={() => setPage(value => value + 1)}>Next</button>}</nav></>}
  </section>;
}

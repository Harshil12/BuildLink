"use client";
import { useEffect, useId, useState, type FormEvent } from "react";

type Status = { configured: boolean; prepared: number; replayEnabled: boolean };
type Entry = { requestId: string; committedAtUtc: string; fileCount: number };
type Page = { items: Entry[]; page: number; pageSize: number; total: number };
type PreparedPage = { items: { requestId: string; preparedAtUtc: string; fileCount: number }[]; page: number; pageSize: number; total: number };

function ReplayEntry({ entry }: { entry: Entry }) {
  const id = useId(); const [reason, setReason] = useState(""); const [confirm, setConfirm] = useState(false);
  const [busy, setBusy] = useState(false); const [message, setMessage] = useState("");
  async function prepare() {
    if (!reason.trim() || !confirm) { setMessage("Enter a reason and confirm this is an isolated restore."); return; }
    setBusy(true);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" }); if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch(`/api/v1/admin/deletion-journal/${entry.requestId}/prepare-replay`, { method: "POST",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify({ confirmation: "RESTORE", reason }) });
      if (response.status === 409) { setMessage("Cannot prepare this record automatically. Review the restored account, requests and receipt."); return; }
      if (!response.ok) throw new Error();
      setMessage("Replay prepared for review in the deletion queue. No account has been removed yet."); setConfirm(false);
    } catch { setMessage("Unable to prepare replay."); } finally { setBusy(false); }
  }
  return <div><label htmlFor={id}>Reason for preparing replay</label><textarea id={id} maxLength={1000} value={reason} onChange={event => setReason(event.target.value)} />
    <label className="checkbox-label"><input type="checkbox" checked={confirm} onChange={event => setConfirm(event.target.checked)} /> This is an isolated restored environment.</label>
    <button type="button" disabled={busy} onClick={() => void prepare()}>Prepare replay</button><p role="status">{message}</p></div>;
}

export function AdminDeletionJournal() {
  const [status, setStatus] = useState<Status | null>(null); const [result, setResult] = useState<Page | null>(null);
  const [message, setMessage] = useState("Loading deletion journal…"); const [after, setAfter] = useState(""); const [page, setPage] = useState(1); const [revision, setRevision] = useState(0);
  const [prepared, setPrepared] = useState<PreparedPage | null>(null); const [preparedPage, setPreparedPage] = useState(1); const [preparedError, setPreparedError] = useState("");
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/admin/deletion-journal/status", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setStatus(await response.json() as Status); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) { setStatus(null); setMessage("Deletion journal is not configured or is unavailable."); } });
    return () => controller.abort();
  }, [revision]);
  useEffect(() => {
    if (!status) return;
    const controller = new AbortController(); const params = new URLSearchParams({ page: String(page) }); if (after) params.set("after", after);
    fetch(`/api/v1/admin/deletion-journal/committed/page?${params}`, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setResult(await response.json() as Page); })
      .catch(() => { if (!controller.signal.aborted) { setResult(null); setMessage("Unable to load journal records."); } });
    return () => controller.abort();
  }, [status, page, after]);
  useEffect(() => {
    if (!status) return;
    const controller = new AbortController();
    fetch(`/api/v1/admin/deletion-journal/prepared/page?page=${preparedPage}`, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setPrepared(await response.json() as PreparedPage); setPreparedError(""); })
      .catch(() => { if (!controller.signal.aborted) { setPrepared(null); setPreparedError("Unable to load prepared journal entries."); } });
    return () => controller.abort();
  }, [status, preparedPage]);
  function filter(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); const value = String(new FormData(event.currentTarget).get("after") ?? "");
    const date = value ? new Date(value) : null;
    if (date && Number.isNaN(date.getTime())) { setMessage("Enter a valid backup time."); return; }
    setAfter(date ? date.toISOString() : ""); setPage(1); setRevision(value => value + 1);
  }
  return <section><h2>Deletion journal and restore</h2><p>Use the independently protected journal to review completed deletions after a backup time. Prepared entries are not confirmed deletions.</p>
    <button type="button" onClick={() => setRevision(value => value + 1)}>Refresh journal</button><p role="status">{message}</p>
    {status && <><p>Unresolved prepared entries: {status.prepared}. Investigate these separately before relying on the journal for a restore.</p>
      <h3>Prepared entries requiring investigation</h3><p>Preparation does not establish that deletion occurred. Check the original system and backups before taking action.</p>
      <p role="status">{preparedError}</p>{prepared && <>{prepared.items.length === 0 && <p>No prepared entries on this page.</p>}{prepared.items.map(entry => <article className="discovery-result" key={entry.requestId}><p>Request: {entry.requestId}</p><p>Prepared: {new Date(entry.preparedAtUtc).toLocaleString()} · Tracked file keys: {entry.fileCount}</p></article>)}
        <nav aria-label="Prepared journal pages"><button type="button" disabled={preparedPage <= 1} onClick={() => setPreparedPage(value => value - 1)}>Previous</button> <span>Page {preparedPage} · {prepared.total} records</span> <button type="button" disabled={preparedPage * prepared.pageSize >= prepared.total} onClick={() => setPreparedPage(value => value + 1)}>Next</button></nav></>}
      <p>Replay preparation: {status.replayEnabled ? "Enabled" : "Disabled"}</p><form onSubmit={filter}><label>Backup time (local time)<input name="after" type="datetime-local" /></label><button type="submit">Find later deletions</button></form>
      {result && <>{result.items.length === 0 && <p>No committed deletions on this page.</p>}{result.items.map(entry => <article className="discovery-result" key={entry.requestId}>
        <p>Request: {entry.requestId}</p><p>Committed: {new Date(entry.committedAtUtc).toLocaleString()} · Tracked file keys: {entry.fileCount}</p>
        {status.replayEnabled && <ReplayEntry entry={entry} />}</article>)}
        <nav aria-label="Deletion journal pages"><button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button> <span>Page {page} · {result.total} records</span> <button type="button" disabled={page * result.pageSize >= result.total} onClick={() => setPage(value => value + 1)}>Next</button></nav></>}
    </>}
  </section>;
}

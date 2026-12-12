"use client";
import { useEffect, useId, useState, type FormEvent } from "react";

type Kind = "applications" | "enquiries" | "audit";
type RecordItem = { id: string; label: string; createdAtUtc: string; retentionHeld: boolean; version: string };
type Page = { items: RecordItem[]; page: number; pageSize: number; total: number };
type Schedule = { kind: Kind; enabled: boolean; days: number | null };

function AccountHoldControl() {
  const [userId, setUserId] = useState(""); const [selected, setSelected] = useState("");
  const [version, setVersion] = useState<string | null>(null); const [reason, setReason] = useState("");
  const [message, setMessage] = useState(""); const [busy, setBusy] = useState(false);
  async function find(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); const id = userId.trim(); if (!id) return;
    setBusy(true); setSelected(""); setVersion(null);
    try {
      const response = await fetch(`/api/v1/admin/retention/accounts/${encodeURIComponent(id)}/hold`, { cache: "no-store" });
      if (response.status === 404) { setSelected(id); setMessage("No account hold found. Verify the account ID before placing a hold."); return; }
      if (!response.ok) throw new Error();
      const hold = await response.json() as { version: string }; setVersion(hold.version); setSelected(id); setMessage("Account hold is active.");
    } catch { setMessage("Unable to check the account hold."); } finally { setBusy(false); }
  }
  async function change() {
    if (!reason.trim() || !selected) { setMessage("Enter a reason for the hold change."); return; }
    setBusy(true);
    try {
      const tokenResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" }); if (!tokenResponse.ok) throw new Error();
      const token = await tokenResponse.json() as { token: string };
      const response = await fetch(`/api/v1/admin/retention/accounts/${encodeURIComponent(selected)}/hold`, { method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": token.token }, body: JSON.stringify({ held: version === null, version, reason }) });
      if (response.status === 409 || response.status === 404) { setSelected(""); setMessage("Account or hold changed. Search again."); return; }
      if (!response.ok) throw new Error();
      if (version === null) { const hold = await response.json() as { version: string }; setVersion(hold.version); setMessage("Account hold placed."); }
      else { setVersion(null); setMessage("Account hold released."); }
      setReason("");
    } catch { setMessage("Unable to update the account hold."); } finally { setBusy(false); }
  }
  return <section><h3>Account deletion hold</h3><p>An account hold blocks account deletion and scheduled removal of associated verification evidence, applications, enquiries and audit events. It does not cover every related record or recall files already queued for removal.</p>
    <form onSubmit={find}><label>Account ID<input value={userId} onChange={event => { setUserId(event.target.value); setSelected(""); }} required /></label><button disabled={busy}>Check hold</button></form>
    {selected && <><label>Reason for hold change<textarea maxLength={1000} value={reason} onChange={event => setReason(event.target.value)} /></label><button type="button" disabled={busy} onClick={() => void change()}>{version ? "Release account hold" : "Place account hold"}</button></>}
    <p role="status">{message}</p></section>;
}

function HoldControl({ kind, item, refresh }: { kind: Kind; item: RecordItem; refresh: () => void }) {
  const labelId = useId(); const [reason, setReason] = useState(""); const [message, setMessage] = useState(""); const [busy, setBusy] = useState(false);
  async function change() {
    if (!reason.trim()) { setMessage("Enter a reason for the hold change."); return; }
    setBusy(true);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch(`/api/v1/admin/retention/${kind}/${item.id}/hold`, { method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify({ version: item.version, held: !item.retentionHeld, reason }) });
      if (response.status === 409) { setMessage("This record changed. Refresh and try again."); return; }
      if (!response.ok) throw new Error();
      setReason(""); setMessage("Hold updated."); refresh();
    } catch { setMessage("Unable to update the hold."); } finally { setBusy(false); }
  }
  return <article className="discovery-result"><p>{item.label} · {new Date(item.createdAtUtc).toLocaleDateString()}</p><p>Record ID: {item.id}</p>
    <p>Retention hold: {item.retentionHeld ? "Active" : "Not active"}</p>
    <label htmlFor={labelId}>Reason for hold change</label><textarea id={labelId} maxLength={1000} value={reason} onChange={event => setReason(event.target.value)} />
    <button type="button" disabled={busy} onClick={() => void change()}>{item.retentionHeld ? "Release hold" : "Place hold"}</button><p role="status">{message}</p></article>;
}

export function AdminSharedRetention() {
  const [kind, setKind] = useState<Kind>("applications"); const [page, setPage] = useState(1); const [id, setId] = useState("");
  const [revision, setRevision] = useState(0); const [result, setResult] = useState<Page | null>(null); const [message, setMessage] = useState("Loading retention records…");
  const [schedules, setSchedules] = useState<Schedule[] | null>(null);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/admin/retention/settings", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setSchedules(await response.json() as Schedule[]); })
      .catch(() => { if (!controller.signal.aborted) setSchedules(null); });
    return () => controller.abort();
  }, []);
  useEffect(() => {
    const controller = new AbortController(); const params = new URLSearchParams({ page: String(page) }); if (id) params.set("id", id);
    fetch(`/api/v1/admin/retention/${kind}/page?${params}`, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setResult(await response.json() as Page); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) { setResult(null); setMessage("Unable to load retention records."); } });
    return () => controller.abort();
  }, [kind, page, id, revision]);
  function search(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); const value = String(new FormData(event.currentTarget).get("id") ?? "").trim();
    if (value && !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)) { setMessage("Enter a valid record ID."); return; }
    setPage(1); setId(value); setRevision(value => value + 1);
  }
  return <section><h2>Shared record and audit holds</h2><p>Holds prevent scheduled retention removal and block account deletion when it would alter a held shared record.</p>
    <AccountHoldControl />
    {schedules ? <ul>{schedules.map(schedule => <li key={schedule.kind}>{schedule.kind}: {schedule.enabled ? "Scheduled" : "Disabled"}{schedule.days !== null ? ` · ${schedule.days} days` : " · No period configured"}</li>)}</ul> : <p>Retention schedules are unavailable.</p>}
    <label>Record type<select value={kind} onChange={event => { setKind(event.target.value as Kind); setPage(1); }}><option value="applications">Applications</option><option value="enquiries">Enquiries</option><option value="audit">Audit events</option></select></label>
    <form onSubmit={search}><label>Find record by ID<input name="id" defaultValue={id} /></label><button type="submit">Find record</button></form>
    <p role="status">{message}</p>{result && <>{result.items.length === 0 && <p>No records on this page.</p>}{result.items.map(item => <HoldControl key={item.id} kind={kind} item={item} refresh={() => setRevision(value => value + 1)} />)}
      <nav aria-label="Shared retention pages"><button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button> <span>Page {page} · {result.total} records</span> <button type="button" disabled={page * result.pageSize >= result.total} onClick={() => setPage(value => value + 1)}>Next</button></nav></>}
  </section>;
}

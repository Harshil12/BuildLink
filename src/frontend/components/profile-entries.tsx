"use client";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { clearFormValidation, validateRange, validateRequiredText } from "../lib/form-validation";
import { actionError } from "../lib/api-errors";
type Entry = { id: string; kind: string; title: string; organisation: string; description: string; startYear: number | null; endYear: number | null; version: string };
const kinds = ["Qualification", "Certification", "Registration", "Experience", "Skill", "Software", "Language"];
export function ProfileEntries() {
  const [items, setItems] = useState<Entry[]>([]);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [revision, setRevision] = useState(0);
  const [selected, setSelected] = useState<Entry | null>(null);
  const [message, setMessage] = useState("Loading profile details…");
  const [ready, setReady] = useState(false);
  useEffect(() => {
    const controller = new AbortController();
    fetch(`/api/v1/profile-entries/mine/page?page=${page}`, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); const result = await response.json() as { items: Entry[]; total: number }; setItems(result.items); setTotal(result.total); setReady(true); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Sign in to manage profile details."); });
    return () => controller.abort();
  }, [page, revision]);
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (!validateRequiredText(event.currentTarget) || !validateRange(event.currentTarget, "startYear", "endYear", "End year")) return; setMessage("");
    const data = new FormData(event.currentTarget);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const start = String(data.get("startYear") ?? ""), end = String(data.get("endYear") ?? "");
      const response = await fetch("/api/v1/profile-entries" + (selected ? "/" + selected.id : ""), {
        method: selected ? "PUT" : "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify({ kind: data.get("kind"), title: data.get("title"), organisation: data.get("organisation"),
          description: data.get("description"), startYear: start ? Number(start) : null, endYear: end ? Number(end) : null,
          ...(selected ? { version: selected.version } : {}) }) });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to save this detail.")); return; }
      const entry = await response.json() as Entry;
      setItems(current => [...current.filter(item => item.id !== entry.id), entry]); setSelected(entry); setRevision(value => value + 1); setMessage("Detail saved.");
    } catch { setMessage("Unable to save. Create your profile first and check the details."); }
  }
  async function remove(entry: Entry) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/profile-entries/" + entry.id, { method: "DELETE", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to remove the detail.")); return; }
      setItems(current => current.filter(item => item.id !== entry.id)); setSelected(null); setRevision(value => value + 1); setMessage("Detail removed.");
    } catch { setMessage("Unable to remove the detail."); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Professional account</p><h1>Profile details</h1>
      <p>These details appear on your public profile when it is published.</p><p role="status" aria-live="polite">{message}</p>
      {ready && <><label>Detail<select value={selected?.id ?? ""} onChange={event => setSelected(items.find(item => item.id === event.target.value) ?? null)}>
        <option value="">Add a detail</option>{selected && !items.some(item => item.id === selected.id) && <option value={selected.id}>{selected.kind}: {selected.title} (current detail)</option>}{items.map(item => <option key={item.id} value={item.id}>{item.kind}: {item.title}</option>)}</select></label>
        <nav aria-label="Profile detail pages"><button type="button" disabled={page <= 1} onClick={() => { setSelected(null); setPage(value => value - 1); }}>Previous</button> <span>Page {page} · {total} details</span> <button type="button" disabled={page * 25 >= total} onClick={() => { setSelected(null); setPage(value => value + 1); }}>Next</button></nav>
        <form key={selected?.id ?? "new"} className="account-form" onSubmit={save} onInput={clearFormValidation}>
          <label>Type<select name="kind" defaultValue={selected?.kind ?? "Qualification"}>{kinds.map(kind => <option key={kind}>{kind}</option>)}</select></label>
          <label>Title<input name="title" required maxLength={160} defaultValue={selected?.title} /></label>
          <label>Organisation (optional)<input name="organisation" maxLength={160} defaultValue={selected?.organisation} /></label>
          <label>Details (optional)<textarea name="description" maxLength={2000} rows={4} defaultValue={selected?.description} /></label>
          <label>Start year (optional)<input name="startYear" type="number" min={1800} max={2100} defaultValue={selected?.startYear ?? ""} /></label>
          <label>End year (optional)<input name="endYear" type="number" min={1800} max={2100} defaultValue={selected?.endYear ?? ""} /></label>
          <button className="button button-primary">Save detail</button>
        </form>{selected && <button className="button button-quiet" type="button" onClick={() => void remove(selected)}>Remove detail</button>}</>}
      <p><Link href="/account/profile">Back to profile</Link></p>
    </section></main>;
}

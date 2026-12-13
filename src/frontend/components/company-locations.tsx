"use client";
import { useEffect, useState, type FormEvent } from "react";
import type { CompanyLocation, PagedResult } from "../lib/api-contracts";
import { clearFormValidation, validateRequiredText } from "../lib/form-validation";
import { actionError } from "../lib/api-errors";
export function CompanyLocations({ companyId }: { companyId: string }) {
  const [items, setItems] = useState<CompanyLocation[]>([]);
  const [message, setMessage] = useState("Loading locations…");
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/companies/" + companyId + "/locations/mine/page?page=" + page, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); const result = await response.json() as PagedResult<CompanyLocation>; setItems(result.items); setTotal(result.total); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Only company owners and administrators can manage locations."); });
    return () => controller.abort();
  }, [companyId, page, revision]);
  async function change(method: "POST" | "DELETE", id?: string, body?: object) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/companies/" + companyId + "/locations" + (id ? "/" + id : ""), {
        method, headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, ...(body ? { body: JSON.stringify(body) } : {}) });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to update the location.")); return; }
      setRevision(value => value + 1);
      setMessage("Location updated.");
    } catch { setMessage("Unable to update the location."); }
  }
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (!validateRequiredText(event.currentTarget)) return; const form = new FormData(event.currentTarget);
    void change("POST", undefined, { city: form.get("city"), state: form.get("state"), country: form.get("country") });
  }
  return <section><h2>Office locations</h2><p role="status" aria-live="polite">{message}</p>
    <form className="account-form" onSubmit={submit} onInput={clearFormValidation}>
      <label>City<input name="city" required maxLength={100} /></label><label>State<input name="state" required maxLength={100} /></label>
      <label>Country<input name="country" required maxLength={100} defaultValue="India" /></label><button className="button button-quiet">Add location</button>
    </form>{items.map(item => <article className="discovery-result" key={item.id}><p>{item.city}, {item.state}, {item.country}</p>
      <button type="button" className="button button-quiet" onClick={() => void change("DELETE", item.id)}>Remove</button></article>)}
    <nav aria-label="Office location pages"><button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button> <span>Page {page} · {total} locations</span> <button type="button" disabled={page * 25 >= total} onClick={() => setPage(value => value + 1)}>Next</button></nav>
  </section>;
}

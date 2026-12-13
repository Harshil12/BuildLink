"use client";
import { useEffect, useState, type FormEvent } from "react";
import { actionError } from "../lib/api-errors";

type User = { id: string; email: string | null; emailConfirmed: boolean; isSuspended: boolean };
type Page = { items: User[]; page: number; pageSize: number; total: number };
export function AdminUsers() {
  const [query, setQuery] = useState("");
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<Page | null>(null);
  const [message, setMessage] = useState("Loading accounts…");
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    const params = new URLSearchParams({ page: String(page) });
    if (query) params.set("q", query);
    fetch("/api/v1/admin/users?" + params, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setResult(await response.json() as Page); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) { setResult(null); setMessage("Unable to load accounts."); } });
    return () => controller.abort();
  }, [query, page, revision]);
  async function change(event: FormEvent<HTMLFormElement>, user: User) {
    event.preventDefault();
    const form = event.currentTarget;
    const reason = new FormData(form).get("reason");
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/admin/users/" + encodeURIComponent(user.id) + "/suspension", { method: "POST",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify({ isSuspended: !user.isSuspended, reason }) });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to update this account.")); return; }
      form.reset(); setRevision(value => value + 1); setMessage("Account updated.");
    } catch { setMessage("Unable to update this account. Administrators cannot suspend themselves or other administrators."); }
  }
  return <section><h2>Accounts</h2><p>Administrators cannot suspend themselves or other administrators.</p>
    <form className="account-form" onSubmit={event => { event.preventDefault(); const value = String(new FormData(event.currentTarget).get("q") ?? "").trim(); setPage(1); setQuery(value); }}>
      <label>Search by email<input name="q" type="search" maxLength={100} defaultValue={query} /></label><button className="button button-quiet">Search accounts</button>
    </form><p role="status" aria-live="polite">{message}</p>
    {result && <><p>{result.total} accounts found</p>{result.items.length === 0 && <p>No accounts match this search.</p>}
      {result.items.map(user => <form key={user.id} className="account-form" onSubmit={event => void change(event, user)}>
        <p>{user.email ?? user.id} · {user.isSuspended ? "Suspended" : "Active"} · {user.emailConfirmed ? "Email confirmed" : "Email unconfirmed"}</p>
        <label>Reason<textarea name="reason" required maxLength={1000} rows={2} /></label><button className="button button-quiet">{user.isSuspended ? "Restore account" : "Suspend account"}</button>
      </form>)}
      <nav aria-label="Account results pages" className="pagination">{result.page > 1 && <button type="button" onClick={() => setPage(value => value - 1)}>Previous</button>}
        {result.page * result.pageSize < result.total && <button type="button" onClick={() => setPage(value => value + 1)}>Next</button>}</nav>
    </>}
  </section>;
}

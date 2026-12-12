"use client";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import type { DeletionRequest, PagedResult } from "../lib/api-contracts";
import { clearFormValidation, validatePassword } from "../lib/form-validation";
type Readiness = { ownedCompanies: { id: string; name: string }[]; isAdministrator: boolean };
export function AccountSettings() {
  const [requests, setRequests] = useState<DeletionRequest[]>([]);
  const [message, setMessage] = useState("Loading account settings…");
  const [ready, setReady] = useState(false);
  const [readiness, setReadiness] = useState<Readiness | null>(null);
  const [passwordMessage, setPasswordMessage] = useState("");
  const [passwordBusy, setPasswordBusy] = useState(false);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    Promise.all(["/api/v1/account/deletion-requests/page?page=" + page, "/api/v1/account/deletion-readiness"].map(url => fetch(url, { cache: "no-store", signal: controller.signal })))
      .then(async ([requestsResponse, readinessResponse]) => { if (!requestsResponse.ok || !readinessResponse.ok) throw new Error(); const result = await requestsResponse.json() as PagedResult<DeletionRequest>; setRequests(result.items); setTotal(result.total); setReadiness(await readinessResponse.json() as Readiness); setReady(true); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Sign in to manage account settings."); });
    return () => controller.abort();
  }, [page, revision]);
  async function change(request?: DeletionRequest) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/account/deletion-requests" + (request ? "/" + request.id + "/cancel" : ""), {
        method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        ...(request ? { body: JSON.stringify({ version: request.version }) } : {}) });
      if (response.status === 409) { setMessage("An active request already exists or has changed."); return; }
      if (!response.ok) throw new Error();
      setPage(1); setRevision(value => value + 1);
      setMessage(request ? "Request cancelled." : "Deletion request submitted for review.");
    } catch { setMessage("Unable to update the request. Please try again."); }
  }
  async function changePassword(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    if (!validatePassword(form, "newPassword")) return;
    const data = new FormData(form);
    if (data.get("newPassword") !== data.get("confirmPassword")) { setPasswordMessage("New passwords do not match."); return; }
    setPasswordBusy(true); setPasswordMessage("");
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/account/change-password", { method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify({ currentPassword: data.get("currentPassword"), newPassword: data.get("newPassword") }) });
      if (!response.ok) throw new Error();
      form.reset(); setReady(false); setReadiness(null); setRequests([]); setMessage(""); setPasswordMessage("Password changed. Please sign in again.");
    } catch { setPasswordMessage("Unable to change password. Check your current password and the new password requirements."); }
    finally { setPasswordBusy(false); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Your account</p><h1>Account settings</h1>
      <h2>Change password</h2><p>Use at least 12 characters, including uppercase and lowercase letters, a number and a symbol.</p>
      {ready && <form className="account-form" onSubmit={changePassword} onInput={clearFormValidation}>
        <label>Current password<input name="currentPassword" type="password" required maxLength={256} autoComplete="current-password" /></label>
        <label>New password<input name="newPassword" type="password" required minLength={12} maxLength={256} autoComplete="new-password" /></label>
        <label>Confirm new password<input name="confirmPassword" type="password" required minLength={12} maxLength={256} autoComplete="new-password" /></label>
        <button className="button button-primary" disabled={passwordBusy}>{passwordBusy ? "Changing…" : "Change password"}</button>
      </form>}<p role="status" aria-live="polite">{passwordMessage}</p>{passwordMessage.startsWith("Password changed") && <p><Link href="/login">Sign in</Link></p>}
      <h2>Account deletion</h2><p>Submitting a request starts a review. It does not immediately delete your account or associated records.</p>
      {readiness && readiness.ownedCompanies.length > 0 && <section><h3>Companies you own</h3><p>Transfer ownership before your deletion request can be completed.</p>
        <ul>{readiness.ownedCompanies.map(company => <li key={company.id}>{company.name}</li>)}</ul><p><Link href="/account/companies">Manage company ownership</Link></p></section>}
      {readiness?.isAdministrator && <p>Administrator access must be reviewed before the account can be deleted.</p>}
      <p role="status" aria-live="polite">{message}</p>
      {ready && <><button type="button" className="button button-quiet" onClick={() => void change()}>Request account deletion</button>
        {requests.map(request => <article className="discovery-result" key={request.id}><p>{request.status} · {new Date(request.createdAtUtc).toLocaleDateString()}</p>
          {(request.status === "Pending" || request.status === "In Review") && <button type="button" className="button button-quiet" onClick={() => void change(request)}>Cancel request</button>}</article>)}
        <nav aria-label="Deletion request history pages"><button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button> <span>Page {page} · {total} requests</span> <button type="button" disabled={page * 20 >= total} onClick={() => setPage(value => value + 1)}>Next</button></nav></>}
      <p><Link href="/account/profile">Profile visibility settings</Link></p>
    </section></main>;
}

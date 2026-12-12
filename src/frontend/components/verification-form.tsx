"use client";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { actionError } from "../lib/api-errors";
import { VerificationDocuments } from "./verification-documents";
import { VerificationHistory } from "./verification-history";
type Company = { id: string; name: string };
type Request = { id: string; type: string; status: string; decisionNote: string; createdAtUtc: string };
export function VerificationForm() {
  const [companies, setCompanies] = useState<Company[]>([]);
  const [requests, setRequests] = useState<Request[]>([]);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [type, setType] = useState("Professional");
  const [message, setMessage] = useState("Loading verification requests…");
  const [ready, setReady] = useState(false);
  async function load() {
    const [companiesResponse, requestsResponse] = await Promise.all([
      fetch("/api/v1/companies/mine", { cache: "no-store" }), fetch(`/api/v1/verification-requests/mine/page?page=${page}`, { cache: "no-store" }),
    ]);
    if (!companiesResponse.ok || !requestsResponse.ok) throw new Error();
    const result = await requestsResponse.json() as { items: Request[]; total: number };
    setCompanies(await companiesResponse.json() as Company[]); setRequests(result.items); setTotal(result.total);
    setReady(true); setMessage("");
  }
  useEffect(() => {
    const controller = new AbortController();
    Promise.all(["/api/v1/companies/mine", `/api/v1/verification-requests/mine/page?page=${page}`].map(url => fetch(url, { cache: "no-store", signal: controller.signal })))
      .then(async ([companiesResponse, requestsResponse]) => {
        if (!companiesResponse.ok || !requestsResponse.ok) throw new Error();
        const result = await requestsResponse.json() as { items: Request[]; total: number };
        setCompanies(await companiesResponse.json() as Company[]); setRequests(result.items); setTotal(result.total); setReady(true); setMessage("");
      }).catch(() => { if (!controller.signal.aborted) setMessage("Sign in to manage verification requests."); });
    return () => controller.abort();
  }, [page]);
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/verification-requests", { method: "POST",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify({ type, companyId: type === "Company" ? form.get("companyId") : null, registrationNumber: form.get("registrationNumber") }) });
      if (response.status === 409) { setMessage("A request of this type is pending or already approved."); return; }
      if (!response.ok) { setMessage(actionError(response.status, "Unable to submit the request. Please try again.")); return; }
      await load(); setMessage("Request submitted for review.");
    } catch { setMessage("Unable to submit. Check your details and try again."); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Trust and verification</p><h1>Verification requests</h1>
      <p>Requests require manual review. Email confirmation does not establish professional qualifications.</p>
      <p role="status" aria-live="polite">{message}</p>
      {ready && <><form className="account-form" onSubmit={submit}>
        <label>Verification type<select value={type} onChange={event => setType(event.target.value)}>
          <option>Professional</option><option>Identity</option><option>Company</option></select></label>
        {type === "Company" && <label>Company<select name="companyId" required defaultValue=""><option value="" disabled>Select company</option>
          {companies.map(company => <option value={company.id} key={company.id}>{company.name}</option>)}</select></label>}
        <label>Registration number (optional)<input name="registrationNumber" maxLength={100} /></label>
        <button className="button button-primary">Submit request</button>
      </form><h2>Your requests</h2>{requests.length === 0 ? <p>{total ? "No requests on this page. Use Previous to see earlier requests." : "No requests yet."}</p> : requests.map(request =>
        <article className="discovery-result" key={request.id}><h3>{request.type}</h3><p>{request.status}</p>
          {request.decisionNote && <p>{request.decisionNote}</p>}
          <VerificationHistory requestId={request.id} />
          {request.status === "Pending" && <VerificationDocuments requestId={request.id} />}</article>)}
        <nav aria-label="Verification request pages"><button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button> <span>Page {page} · {total} requests</span> <button type="button" disabled={page * 25 >= total} onClick={() => setPage(value => value + 1)}>Next</button></nav></>}
    </section></main>;
}

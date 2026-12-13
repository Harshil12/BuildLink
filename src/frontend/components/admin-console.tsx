"use client";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { AdminVerificationDocuments } from "./admin-verification-documents";
import { TaxonomyAdmin } from "./taxonomy-admin";
import { AdminUsers } from "./admin-users";
import { AdminModeration } from "./admin-moderation";
import { AdminAudit } from "./admin-audit";
import { VerificationHistory } from "./verification-history";
import { AdminVerificationHistory } from "./admin-verification-history";
import { AdminStorageCleanup } from "./admin-storage-cleanup";
import { AdminVerificationHold } from "./admin-verification-hold";
import { AdminVerificationRetention } from "./admin-verification-retention";
import { AdminSharedRetention } from "./admin-shared-retention";
import { actionError } from "../lib/api-errors";
type Category = { id: string; name: string; slug: string; isActive: boolean };
type Verification = { id: string; userId: string | null; type: string; registrationNumber: string; version: string; retentionHeld: boolean };
type Deletion = { id: string; userId: string; status: string; version: string };
type DeletionImpact = { hasProfile: boolean; ownedCompanies: number; memberships: number; applications: number; sentEnquiries: number; receivedEnquiries: number; verificationRequests: number; resumes: number; projects: number; reports: number; ownershipTransfers: number };
type Report = { id: string; resourceType: string; resourceId: string; reason: string; version: string };
type Analytics = { users: number; companies: number; publishedProfessionals: number; publishedJobs: number; pendingVerifications: number; openReports: number };
type Page<T> = { items: T[]; total: number };
function QueuePages({ label, page, total, change }: { label: string; page: number; total: number; change: (page: number) => void }) {
  return <nav aria-label={`${label} pages`}><button type="button" disabled={page <= 1} onClick={() => change(page - 1)}>Previous</button> <span>Page {page} · {total} requests</span> <button type="button" disabled={page * 25 >= total} onClick={() => change(page + 1)}>Next</button></nav>;
}
export function AdminConsole() {
  const [categories, setCategories] = useState<Category[]>([]);
  const [verification, setVerification] = useState<Verification[]>([]);
  const [reviewedVerification, setReviewedVerification] = useState<Verification[]>([]);
  const [deletions, setDeletions] = useState<Deletion[]>([]);
  const [verificationPage, setVerificationPage] = useState(1);
  const [verificationTotal, setVerificationTotal] = useState(0);
  const [approvedPage, setApprovedPage] = useState(1);
  const [approvedTotal, setApprovedTotal] = useState(0);
  const [deletionPage, setDeletionPage] = useState(1);
  const [deletionTotal, setDeletionTotal] = useState(0);
  const [impacts, setImpacts] = useState<Record<string, DeletionImpact>>({});
  const [reports, setReports] = useState<Report[]>([]);
  const [reportPage, setReportPage] = useState(1);
  const [reportTotal, setReportTotal] = useState(0);
  const [analytics, setAnalytics] = useState<Analytics | null>(null);
  const [message, setMessage] = useState("Loading administration…");
  const [ready, setReady] = useState(false);
  async function load() {
    const [categoriesResponse, verificationResponse, deletionResponse, reportsResponse, analyticsResponse, reviewedResponse] = await Promise.all([
      fetch("/api/v1/admin/categories", { cache: "no-store" }), fetch(`/api/v1/admin/verification-requests/queue/page?status=Pending&page=${verificationPage}`, { cache: "no-store" }), fetch(`/api/v1/admin/deletion-requests/page?page=${deletionPage}`, { cache: "no-store" }),
      fetch(`/api/v1/admin/reports/page?page=${reportPage}`, { cache: "no-store" }),
      fetch("/api/v1/admin/analytics", { cache: "no-store" }),
      fetch(`/api/v1/admin/verification-requests/queue/page?status=Approved&page=${approvedPage}`, { cache: "no-store" }),
    ]);
    if (!categoriesResponse.ok || !verificationResponse.ok || !deletionResponse.ok || !reportsResponse.ok || !analyticsResponse.ok || !reviewedResponse.ok) throw new Error();
    const reportResult = await reportsResponse.json() as { items: Report[]; total: number };
    const pending = await verificationResponse.json() as Page<Verification>; const approved = await reviewedResponse.json() as Page<Verification>; const deletion = await deletionResponse.json() as Page<Deletion>;
    setCategories(await categoriesResponse.json() as Category[]); setVerification(pending.items); setVerificationTotal(pending.total); setReviewedVerification(approved.items); setApprovedTotal(approved.total); setDeletions(deletion.items); setDeletionTotal(deletion.total); setReports(reportResult.items); setReportTotal(reportResult.total); setAnalytics(await analyticsResponse.json() as Analytics); setReady(true); setMessage("");
  }
  useEffect(() => {
    const controller = new AbortController();
    Promise.all([
      fetch("/api/v1/admin/categories", { cache: "no-store", signal: controller.signal }),
      fetch(`/api/v1/admin/verification-requests/queue/page?status=Pending&page=${verificationPage}`, { cache: "no-store", signal: controller.signal }),
      fetch(`/api/v1/admin/deletion-requests/page?page=${deletionPage}`, { cache: "no-store", signal: controller.signal }),
      fetch(`/api/v1/admin/reports/page?page=${reportPage}`, { cache: "no-store", signal: controller.signal }),
      fetch("/api/v1/admin/analytics", { cache: "no-store", signal: controller.signal }),
      fetch(`/api/v1/admin/verification-requests/queue/page?status=Approved&page=${approvedPage}`, { cache: "no-store", signal: controller.signal }),
    ]).then(async ([categoriesResponse, verificationResponse, deletionResponse, reportsResponse, analyticsResponse, reviewedResponse]) => {
      if (!categoriesResponse.ok || !verificationResponse.ok || !deletionResponse.ok || !reportsResponse.ok || !analyticsResponse.ok || !reviewedResponse.ok) throw new Error();
      const reportResult = await reportsResponse.json() as { items: Report[]; total: number };
      const pending = await verificationResponse.json() as Page<Verification>; const approved = await reviewedResponse.json() as Page<Verification>; const deletion = await deletionResponse.json() as Page<Deletion>;
      setCategories(await categoriesResponse.json() as Category[]); setVerification(pending.items); setVerificationTotal(pending.total); setReviewedVerification(approved.items); setApprovedTotal(approved.total); setDeletions(deletion.items); setDeletionTotal(deletion.total); setReports(reportResult.items); setReportTotal(reportResult.total); setAnalytics(await analyticsResponse.json() as Analytics); setReady(true); setMessage("");
    }).catch(() => { if (!controller.signal.aborted) setMessage("Administrator access is required."); });
    return () => controller.abort();
  }, [reportPage, verificationPage, approvedPage, deletionPage]);
  async function mutate(path: string, method: string, body?: object) {
    setMessage("");
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/admin/" + path, { method,
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        ...(body ? { body: JSON.stringify(body) } : {}) });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to save the change. Please try again.")); return; }
      await load(); setMessage("Change saved.");
    } catch { setMessage("Unable to save the change. Check access and try again."); }
  }
  async function loadImpact(id: string) {
    try {
      const response = await fetch("/api/v1/admin/deletion-requests/" + id + "/impact", { cache: "no-store" });
      if (!response.ok) throw new Error();
      const impact = await response.json() as DeletionImpact;
      setImpacts(current => ({ ...current, [id]: impact })); setMessage("");
    } catch { setMessage("Unable to load deletion impact. Refresh and try again."); }
  }
  async function completeDeletion(event: FormEvent<HTMLFormElement>, item: Deletion) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    if (data.get("confirmation") !== "DELETE") { setMessage("Type DELETE to confirm account removal."); return; }
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/admin/deletion-requests/" + item.id + "/complete", { method: "POST",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify({ version: item.version, confirmation: data.get("confirmation"), reason: data.get("reason") }) });
      if (response.status === 503) { setMessage("Limited account deletion is disabled in this environment."); return; }
      if (response.status === 409) { setMessage("Account deletion is blocked by an active upload, shared records, permissions or a changed request. Refresh the record counts and try again."); return; }
      if (!response.ok) throw new Error();
      await load(); setMessage("Account removed. Review file cleanup for request " + item.id + " in File cleanup below.");
    } catch { setMessage("Unable to complete account deletion."); }
  }
  function categorySubmit(event: FormEvent<HTMLFormElement>, category: Category) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    void mutate("categories/" + category.id, "PUT", { name: form.get("name"), isActive: form.get("isActive") === "on" });
  }
  function verificationSubmit(event: FormEvent<HTMLFormElement>, item: Verification) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    void mutate("verification-requests/" + item.id + "/decision", "POST",
      { status: form.get("status"), note: form.get("note"), version: item.version, evidenceReviewed: form.get("evidenceReviewed") === "on" });
  }
  function reportSubmit(event: FormEvent<HTMLFormElement>, item: Report) {
    event.preventDefault(); const form = new FormData(event.currentTarget);
    void mutate("reports/" + item.id + "/resolve", "POST", { status: form.get("status"), note: form.get("note"), version: item.version });
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Platform administration</p><h1>Administration</h1>
      <p role="status" aria-live="polite">{message}</p>
      {ready && <>{analytics && <section><h2>Platform activity</h2>
        <p>Accounts: {analytics.users} · Companies: {analytics.companies}</p>
        <p>Published professionals: {analytics.publishedProfessionals} · Published jobs: {analytics.publishedJobs}</p>
        <p>Pending verifications: {analytics.pendingVerifications} · Open reports: {analytics.openReports}</p></section>}<h2>Professional categories</h2>
        <form className="account-form" onSubmit={event => {
          event.preventDefault(); const form = new FormData(event.currentTarget);
          void mutate("categories", "POST", { name: form.get("name"), slug: form.get("slug") });
        }}>
          <label>New category name<input name="name" required maxLength={100} /></label>
          <label>URL slug<input name="slug" required maxLength={100} pattern="[a-z0-9]+(-[a-z0-9]+)*" /></label>
          <button className="button button-primary">Add category</button>
        </form>
        {categories.map(category => <form key={category.id} className="account-form" onSubmit={event => categorySubmit(event, category)}>
          <label>Name<input name="name" defaultValue={category.name} required maxLength={100} /></label>
          <p className="form-hint">Slug: {category.slug}</p>
          <label className="checkbox-label"><input name="isActive" type="checkbox" defaultChecked={category.isActive} /> Active</label>
          <button className="button button-quiet">Save category</button>
        </form>)}
        <TaxonomyAdmin categories={categories} />
        <AdminModeration />
        <AdminVerificationRetention /><AdminSharedRetention /><h2>Verification queue</h2><p>Review evidence independently before recording a decision. Approval does not imply an external authority check unless actually performed.</p>
        {verification.length === 0 ? <p>{verificationTotal ? "No requests on this page. Use Previous to see earlier requests." : "No pending requests."}</p> : verification.map(item =>
          <form key={item.id} className="account-form" onSubmit={event => verificationSubmit(event, item)}>
            <p>{item.type} · User {item.userId ?? "Former submitter"}{item.registrationNumber ? " · Registration " + item.registrationNumber : ""}</p>
            <AdminVerificationDocuments requestId={item.id} />
            <AdminVerificationHold requestId={item.id} version={item.version} held={item.retentionHeld} onUpdated={() => void load().catch(() => setMessage("Unable to refresh administration."))} />
            <label>Decision<select name="status"><option value="Approved">Approve</option><option value="Rejected">Reject</option></select></label>
            <label>Review note<textarea name="note" required maxLength={1000} rows={3} /></label>
            <label className="checkbox-label"><input name="evidenceReviewed" type="checkbox" /> I reviewed the submitted evidence (required to approve).</label>
            <button className="button button-quiet">Record decision</button>
          </form>)}
        <QueuePages label="Pending verification" page={verificationPage} total={verificationTotal} change={setVerificationPage} />
        <h2>Approved verification requests</h2>{reviewedVerification.length === 0 ? <p>{approvedTotal ? "No requests on this page. Use Previous to see earlier requests." : "No approved requests."}</p> : reviewedVerification.map(item =>
          <form key={item.id} className="account-form" onSubmit={event => {
            event.preventDefault(); const form = new FormData(event.currentTarget);
            void mutate("verification-requests/" + item.id + "/revoke", "POST", { note: form.get("note"), version: item.version });
          }}><p>{item.type} · User {item.userId ?? "Former submitter"}</p><AdminVerificationHold requestId={item.id} version={item.version} held={item.retentionHeld} onUpdated={() => void load().catch(() => setMessage("Unable to refresh administration."))} /><label>Revocation reason<textarea name="note" required maxLength={1000} rows={3} /></label>
            <VerificationHistory requestId={item.id} admin />
            <button className="button button-quiet">Revoke verification</button></form>)}
        <QueuePages label="Approved verification" page={approvedPage} total={approvedTotal} change={setApprovedPage} />
        <AdminVerificationHistory />
        <h2>Deletion requests</h2><p>Starting review does not delete an account. Ownership and retention must be resolved before deletion.</p>
        {deletions.length === 0 ? <p>{deletionTotal ? "No requests on this page. Use Previous to see earlier requests." : "No active requests."}</p> : deletions.map(item =>
          <article className="discovery-result" key={item.id}><p>User {item.userId} · {item.status}</p><p>Request: {item.id}</p>
            <button type="button" className="button button-quiet" onClick={() => void loadImpact(item.id)}>View associated records</button>
            {impacts[item.id] && <div><p>Counts are a snapshot, not a deletion action. Review shared records and retention before processing.</p><ul>
              <li>Owned companies: {impacts[item.id].ownedCompanies}; memberships: {impacts[item.id].memberships}</li>
              <li>Professional profile: {impacts[item.id].hasProfile ? "Yes" : "No"}; projects: {impacts[item.id].projects}</li>
              <li>Applications: {impacts[item.id].applications}; resumes: {impacts[item.id].resumes}</li>
              <li>Enquiries sent: {impacts[item.id].sentEnquiries}; received: {impacts[item.id].receivedEnquiries}</li>
              <li>Verification requests: {impacts[item.id].verificationRequests}; reports: {impacts[item.id].reports}; ownership transfers: {impacts[item.id].ownershipTransfers}</li>
            </ul></div>}
            {item.status === "Pending" && <button type="button" className="button button-quiet" onClick={() => void mutate("deletion-requests/" + item.id + "/review", "POST", { version: item.version })}>Start review</button>}
            {item.status === "In Review" && <form className="account-form" onSubmit={event => void completeDeletion(event, item)}>
              <p>Limited deletion is available only when enabled by the operator and after company ownership is resolved. It removes personal data, retains limited shared records and queues personal files for deletion; audit records remain. Review the retention policy before use.</p>
              <label>Reason<textarea name="reason" required maxLength={1000} rows={2} /></label>
              <label>Type DELETE to confirm<input name="confirmation" required autoComplete="off" /></label>
              <button className="button button-quiet">Delete eligible account</button>
            </form>}</article>)}
        <QueuePages label="Deletion request" page={deletionPage} total={deletionTotal} change={setDeletionPage} />
        <AdminUsers />
        <h2>Content reports</h2>{reports.length === 0 ? <p>{reportTotal === 0 ? "No open reports." : "No reports on this page. Use Previous to see earlier reports."}</p> : reports.map(report =>
          <form key={report.id} className="account-form" onSubmit={event => reportSubmit(event, report)}>
            <p>{report.resourceType} · {report.resourceId}</p><p className="profile-biography">{report.reason}</p>
            <label>Outcome<select name="status"><option>Resolved</option><option>Dismissed</option></select></label>
            <label>Review note<textarea name="note" required maxLength={1000} rows={3} /></label><button className="button button-quiet">Record outcome</button>
          </form>)}
        <nav aria-label="Report pages"><button type="button" disabled={reportPage <= 1} onClick={() => setReportPage(page => page - 1)}>Previous</button> <span>Page {reportPage} · {reportTotal} open reports</span> <button type="button" disabled={reportPage * 25 >= reportTotal} onClick={() => setReportPage(page => page + 1)}>Next</button></nav>
        <AdminStorageCleanup />
        <AdminAudit />
      </>}
    </section></main>;
}

"use client";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { actionError } from "../lib/api-errors";

export function ApplyForm({ jobId }: { jobId: string }) {
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);
  const [resumes, setResumes] = useState<{ id: string; displayName: string }[]>([]);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/account/resumes", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (response.ok) setResumes(await response.json() as { id: string; displayName: string }[]); })
      .catch(() => {});
    return () => controller.abort();
  }, []);
  async function apply(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    setBusy(true); setMessage("");
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (csrfResponse.status === 429) { setMessage("Too many requests. Wait a minute, then try again; your application is still here."); return; }
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/jobs/" + jobId + "/applications", {
        method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify({ coverLetter: data.get("coverLetter"), resumeDocumentId: data.get("resumeDocumentId") || null, shareProfileWithEmployer: data.get("shareProfile") === "on" }),
      });
      if (response.status === 401) { setMessage("Sign in to apply."); return; }
      if (response.status === 409) { setMessage("Create a professional profile first and ensure you do not already have an active application."); return; }
      if (!response.ok) { setMessage(actionError(response.status, "Unable to submit the application. Please try again.")); return; }
      setMessage("Application submitted.");
    } catch { setMessage("Unable to submit the application. Please try again."); }
    finally { setBusy(false); }
  }
  return <section><h2>Apply</h2><form className="account-form" onSubmit={apply}>
    <label>Cover letter (optional)<textarea name="coverLetter" maxLength={5000} rows={6} /></label>
    <label>Attach resume<select name="resumeDocumentId" defaultValue=""><option value="">No resume</option>
      {resumes.map(resume => <option key={resume.id} value={resume.id}>{resume.displayName}</option>)}</select></label>
    <label className="checkbox-label"><input name="shareProfile" type="checkbox" /> Share my professional profile and its qualifications, certifications, registrations, experience, skills, software and languages with this employer, including when my profile is unpublished.</label>
    <p className="form-hint">Employers see your current profile details, including later changes. You can stop sharing from your applications. The attached resume is shared separately.</p>
    <p><Link href="/account/resumes">Manage resumes</Link></p>
    <button className="button button-primary" disabled={busy}>{busy ? "Submitting…" : "Submit application"}</button>
  </form><p role="status" aria-live="polite">{message}</p><p><Link href="/account/applications">Your applications</Link></p></section>;
}

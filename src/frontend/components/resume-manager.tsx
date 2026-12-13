"use client";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { clearFormValidation, validateRequiredText, validateUploadSize } from "../lib/form-validation";
import { actionError } from "../lib/api-errors";
type Resume = { id: string; displayName: string; createdAtUtc: string };
export function ResumeManager() {
  const [items, setItems] = useState<Resume[]>([]);
  const [message, setMessage] = useState("Loading resumes…");
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/account/resumes", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setItems(await response.json() as Resume[]); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Sign in to manage resumes."); });
    return () => controller.abort();
  }, []);
  async function upload(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); const form = event.currentTarget;
    if (!validateRequiredText(form) || !validateUploadSize(form, "file", 8)) return;
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/account/resumes", { method: "POST", headers: { "X-CSRF-TOKEN": csrf.token }, body: new FormData(form) });
      if (response.status === 503) { setMessage("Resume uploads are temporarily unavailable. Please try again later."); return; }
      if (response.status === 400) { setMessage("This file could not be accepted. Choose a valid PDF within the size limit."); return; }
      if (!response.ok) { setMessage(actionError(response.status, "Unable to upload the resume.")); return; }
      const item = await response.json() as Resume;
      setItems(current => [item, ...current]); form.reset(); setMessage("Resume uploaded.");
    } catch { setMessage("Unable to upload. Use a PDF under 5 MB and try again."); }
  }
  async function remove(id: string) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/account/resumes/" + id, { method: "DELETE", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (response.status === 409) { setMessage("This resume cannot be removed while it is attached to an application or the account is under a retention hold."); return; }
      if (!response.ok) { setMessage(actionError(response.status, "Unable to remove the resume.")); return; }
      setItems(current => current.filter(item => item.id !== id)); setMessage("Resume removed.");
    } catch { setMessage("Unable to remove the resume."); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Professional account</p><h1>Resumes</h1>
      <p>Resumes are private. A resume is shared with the employer only when you attach it to an application.</p>
      <form className="account-form" onSubmit={upload} onInput={clearFormValidation}><label>Label<input name="name" required maxLength={160} /></label>
        <label>PDF file<input name="file" type="file" accept="application/pdf" required /></label>
        <button className="button button-primary">Upload resume</button></form>
      <p role="status" aria-live="polite">{message}</p>{items.map(item => <article className="discovery-result" key={item.id}>
        <h3><a href={"/api/v1/account/resumes/" + item.id}>{item.displayName}</a></h3>
        <button className="button button-quiet" type="button" onClick={() => void remove(item.id)}>Remove</button></article>)}
    </section></main>;
}

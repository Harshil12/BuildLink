"use client";
import { useState, type FormEvent } from "react";
import { clearFormValidation, validateRequiredText } from "../lib/form-validation";
export function ReportForm({ type, id }: { type: "Professional" | "Company" | "Job" | "Portfolio"; id: string }) {
  const [message, setMessage] = useState("");
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!validateRequiredText(event.currentTarget)) return;
    const form = new FormData(event.currentTarget);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/reports", { method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify({ resourceType: type, resourceId: id, reason: form.get("reason") }) });
      if (response.status === 401) { setMessage("Sign in to report content."); return; }
      if (response.status === 429) { setMessage("Too many reports. Please try again later."); return; }
      if (!response.ok) throw new Error();
      setMessage("Report submitted for review.");
    } catch { setMessage("Unable to submit the report. Please try again."); }
  }
  return <details><summary>Report this content</summary><form className="account-form" onSubmit={submit} onInput={clearFormValidation}>
    <label>Reason<textarea name="reason" required maxLength={2000} rows={4} /></label>
    <button className="button button-quiet">Submit report</button></form><p role="status" aria-live="polite">{message}</p></details>;
}

"use client";
import { useState, type FormEvent } from "react";
import Link from "next/link";
export function EnquiryForm({ recipientId, type }: { recipientId: string; type: "company" | "professional" }) {
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);
  const [contactMethod, setContactMethod] = useState("Email");
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); setBusy(true); setMessage("");
    const form = new FormData(event.currentTarget);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/enquiries", { method: "POST",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify({ companyId: type === "company" ? recipientId : null,
          professionalProfileId: type === "professional" ? recipientId : null,
          title: form.get("title"), description: form.get("description"), location: form.get("location"), contactEmail: form.get("contactEmail"),
          projectType: form.get("projectType"), budgetRange: form.get("budgetRange"), timeline: form.get("timeline"),
          preferredContactMethod: contactMethod, contactPhone: contactMethod === "Phone" ? form.get("contactPhone") : null }) });
      if (response.status === 401) { setMessage("Sign in to send an enquiry."); return; }
      if (response.status === 429) { setMessage("Too many enquiries. Please try again later."); return; }
      if (!response.ok) throw new Error();
      setMessage("Enquiry submitted.");
    } catch { setMessage("Unable to send the enquiry. Please try again."); }
    finally { setBusy(false); }
  }
  return <section><h2>Enquire about a project</h2><form className="account-form" onSubmit={submit}>
    <label>Project title<input name="title" required maxLength={160} /></label>
    <label>Project type<input name="projectType" required maxLength={100} /></label>
    <label>Location<input name="location" required maxLength={160} /></label>
    <label>Estimated budget range (optional)<input name="budgetRange" maxLength={100} /></label>
    <label>Expected timeline (optional)<input name="timeline" maxLength={100} /></label>
    <label>Contact email<input name="contactEmail" type="email" required maxLength={256} autoComplete="email" /></label>
    <label>Preferred contact method<select value={contactMethod} onChange={event => setContactMethod(event.target.value)}><option>Email</option><option>Phone</option></select></label>
    {contactMethod === "Phone" && <label>Contact phone<input name="contactPhone" type="tel" required maxLength={30} autoComplete="tel" pattern="[0-9+() -]{7,30}" /></label>}
    <p className="form-hint">Your contact details are shared with the recipient of this enquiry.</p>
    <label>Project description<textarea name="description" required maxLength={5000} rows={6} /></label>
    <button className="button button-primary" disabled={busy}>{busy ? "Sending…" : "Send enquiry"}</button>
  </form><p role="status" aria-live="polite">{message}</p><p><Link href="/account/enquiries">Your enquiries</Link></p></section>;
}

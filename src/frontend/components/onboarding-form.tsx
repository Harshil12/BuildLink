"use client";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { clearFormValidation, validateRequiredText } from "../lib/form-validation";
type Onboarding = { intendedUse: string; city: string; isComplete: boolean; version: string };
export function OnboardingForm() {
  const [item, setItem] = useState<Onboarding | null>(null);
  const [ready, setReady] = useState(false);
  const [message, setMessage] = useState("Loading setup…");
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/account/onboarding", { cache: "no-store", signal: controller.signal })
      .then(async response => {
        if (response.status === 404) { setReady(true); setMessage(""); return; }
        if (!response.ok) throw new Error();
        setItem(await response.json() as Onboarding); setReady(true); setMessage("");
      }).catch(() => { if (!controller.signal.aborted) setMessage("Sign in to set up your account."); });
    return () => controller.abort();
  }, []);
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!validateRequiredText(event.currentTarget)) return;
    const form = new FormData(event.currentTarget);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/account/onboarding", { method: "PUT",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify({ intendedUse: form.get("intendedUse"), city: form.get("city"), isComplete: true, version: item?.version ?? null }) });
      if (response.status === 409) { setMessage("Your settings changed elsewhere. Refresh before saving."); return; }
      if (!response.ok) throw new Error();
      setItem(await response.json() as Onboarding); setMessage("Your preferences are saved. Follow the suggested steps below when you are ready.");
    } catch { setMessage("Unable to save setup. Please try again."); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Getting started</p><h1>Set up your account</h1>
      <p>Choose how you plan to use BuildLink. You can change this later and use more than one part of the platform.</p>
      <p role="status" aria-live="polite">{message}</p>
      {ready && <form className="account-form" onSubmit={submit} onInput={clearFormValidation}>
        <label>Primary use<select name="intendedUse" defaultValue={item?.intendedUse ?? "Professional"}>
          <option value="Professional">Professional</option><option value="Company">Company or studio</option><option value="Client">Client</option></select></label>
        <label>City<input name="city" required maxLength={100} defaultValue={item?.city ?? "Mumbai"} /></label>
        <button className="button button-primary">Save and continue</button>
      </form>}
      {item && <section aria-labelledby="setup-next-steps"><h2 id="setup-next-steps">Your next steps</h2>
        <p>Your preferences are saved for {item.city}. You can complete these steps in any order and return later.</p>
        {item.intendedUse === "Professional" && <ol>
          <li><Link href="/account/profile">Create your professional profile</Link>, including your name, profession, location and availability.</li>
          <li><Link href="/account/profile/details">Add qualifications and experience</Link>, then add <Link href="/account/portfolio">portfolio projects</Link> if you wish.</li>
          <li>Review your profile visibility and enquiry preferences in <Link href="/account/profile">professional profile settings</Link>.</li>
          <li><Link href="/jobs">Explore opportunities</Link> or return to <Link href="/account">your account</Link>.</li>
        </ol>}
        {item.intendedUse === "Company" && <ol>
          <li><Link href="/account/companies">Create a company profile</Link> and add your company details and locations.</li>
          <li>Add your team and review your company visibility and enquiry preferences in <Link href="/account/companies">company settings</Link>.</li>
          <li><Link href="/account/portfolio">Showcase projects</Link> or <Link href="/account/jobs">manage job listings</Link>.</li>
          <li><Link href="/professionals">Find professionals</Link> or return to <Link href="/account">your account</Link>.</li>
        </ol>}
        {item.intendedUse === "Client" && <ol>
          <li><Link href="/professionals">Find professionals</Link> or <Link href="/companies">browse companies</Link>.</li>
          <li>Save profiles or send an enquiry to someone accepting new projects.</li>
          <li><Link href="/account/enquiries">Track your enquiries</Link> or return to <Link href="/account">your account</Link>.</li>
        </ol>}
      </section>}
      <p><Link href="/account">Go to account</Link></p>
    </section></main>;
}

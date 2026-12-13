"use client";
import { useState, type FormEvent } from "react";
import Link from "next/link";
import { clearFormValidation, validatePassword, validateRequiredText } from "../lib/form-validation";
export function RecoveryForm({ mode }: { mode: "forgot" | "reset" }) {
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (!validateRequiredText(event.currentTarget) || mode === "reset" && !validatePassword(event.currentTarget, "password")) return; setBusy(true); setMessage("");
    const form = new FormData(event.currentTarget);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/auth/" + (mode === "forgot" ? "forgot-password" : "reset-password"), {
        method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify(mode === "forgot" ? { email: form.get("email") } :
          { userId: form.get("userId"), token: form.get("token"), password: form.get("password") }),
      });
      if (!response.ok) throw new Error();
      setMessage(mode === "forgot" ? "If the account is eligible, a reset code will be sent to its email address." : "Password reset. You can now sign in.");
    } catch { setMessage("Unable to complete the request. Check your details and try again."); }
    finally { setBusy(false); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">BuildLink account</p>
      <h1>{mode === "forgot" ? "Reset your password" : "Choose a new password"}</h1>
      <form className="account-form" onSubmit={submit} onInput={clearFormValidation}>
        {mode === "forgot" ? <label>Email address<input name="email" type="email" autoComplete="email" required maxLength={256} /></label> : <>
          <label>User ID<input name="userId" required maxLength={256} /></label>
          <label>Reset code<input name="token" required maxLength={8192} /></label>
          <label>New password<input name="password" type="password" autoComplete="new-password" required minLength={12} maxLength={256} /></label>
          <p className="form-hint">Use at least 12 characters, including uppercase, lowercase, a number and a symbol.</p>
        </>}
        <button className="button button-primary" disabled={busy}>{busy ? "Please wait…" : mode === "forgot" ? "Send reset code" : "Reset password"}</button>
      </form><p role="status" aria-live="polite">{message}</p>
      <p className="account-links"><Link href="/login">Sign in</Link> · <Link href="/reset-password">Enter reset code</Link></p>
    </section></main>;
}

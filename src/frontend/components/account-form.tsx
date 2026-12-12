"use client";

import { useState, type FormEvent } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { clearFormValidation, validatePassword, validateRequiredText } from "../lib/form-validation";

type Mode = "register" | "login" | "verify";

export function AccountForm({ mode }: { mode: Mode }) {
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);
  const router = useRouter();
  const title = mode === "register" ? "Join BuildLink" : mode === "login" ? "Sign in" : "Confirm your email";

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!validateRequiredText(event.currentTarget) || mode === "register" && !validatePassword(event.currentTarget, "password")) return;
    setBusy(true);
    setMessage("");
    const data = new FormData(event.currentTarget);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (csrfResponse.status === 429) { setMessage("Too many requests. Wait a minute and try again."); return; }
      if (!csrfResponse.ok) throw new Error("Unable to start a secure session.");
      const csrf = await csrfResponse.json() as { token: string };
      const body = mode === "verify"
        ? { userId: data.get("userId"), token: data.get("token") }
        : { email: data.get("email"), password: data.get("password") };
      const endpoint = mode === "verify" ? "verify-email" : mode;
      const response = await fetch("/api/v1/auth/" + endpoint, {
        method: "POST",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify(body),
      });
      if (!response.ok) {
        setMessage(mode === "login" ? "Unable to sign in. Check your details and email confirmation." :
          mode === "verify" ? "Unable to confirm the email. Check the code and try again." :
          "Unable to register. Check your details and try again.");
        return;
      }
      if (mode === "login") { router.push("/account"); return; }
      setMessage(mode === "register" ? "If the address can be registered, check your email for a confirmation code." :
        mode === "verify" ? "Email confirmed. You can now sign in." :
        "Signed in. You can now edit your professional profile.");
    } catch {
      setMessage("The service is unavailable. Please try again later.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <main className="account-page">
      <Link className="wordmark" href="/">Build<span>Link</span></Link>
      <section className="account-panel">
        <p className="eyebrow">BuildLink account</p>
        <h1>{title}</h1>
        <p>{mode === "verify" ? "Enter the user ID and verification code from your email." : "Connect with the people shaping the built environment."}</p>
        <form onSubmit={submit} onInput={clearFormValidation} className="account-form">
          {mode === "verify" ? <>
            <label>User ID<input name="userId" autoComplete="off" required maxLength={256} /></label>
            <label>Verification code<input name="token" autoComplete="off" required maxLength={8192} /></label>
          </> : <>
            <label>Email address<input name="email" type="email" autoComplete="email" required maxLength={256} /></label>
            <label>Password<input name="password" type="password" autoComplete={mode === "login" ? "current-password" : "new-password"} required maxLength={256} minLength={mode === "register" ? 12 : undefined} aria-describedby={mode === "register" ? "password-guidance" : undefined} /></label>
          </>}
          {mode === "register" && <p className="form-hint" id="password-guidance">Use at least 12 characters, including uppercase, lowercase, a number and a symbol.</p>}
          <button className="button button-primary" disabled={busy}>{busy ? "Please wait…" : title}</button>
        </form>
        <p className={message ? "form-feedback" : undefined} role="status" aria-live="polite">{message}</p>
        {mode === "login" && message.startsWith("Signed in.") && <p><Link href="/account/profile">Edit your profile</Link> · <Link href="/account/portfolio">Portfolio</Link> · <Link href="/account/verification">Verification</Link> · <Link href="/account/applications">Applications</Link> · <Link href="/account/enquiries">Enquiries</Link> · <Link href="/account/companies">Manage companies</Link> · <Link href="/account/jobs">Manage jobs</Link></p>}
        <p className="account-links"><Link href="/login">Sign in</Link> · <Link href="/register">Register</Link> · <Link href="/verify-email">Confirm email</Link> · <Link href="/forgot-password">Forgot password</Link></p>
      </section>
    </main>
  );
}

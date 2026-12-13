"use client";
import { useState } from "react";
export function SaveButton({ kind, id }: { kind: "jobs" | "professionals" | "companies"; id: string }) {
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);
  async function save() {
    setBusy(true);
    try {
      const response = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!response.ok) throw new Error();
      const csrf = await response.json() as { token: string };
      const saved = await fetch("/api/v1/saved/" + kind + "/" + id, { method: "POST", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (saved.status === 401) { setMessage("Sign in to save this item."); return; }
      if (!saved.ok) throw new Error();
      setMessage("Saved to your account.");
    } catch { setMessage("Unable to save. Please try again."); }
    finally { setBusy(false); }
  }
  return <div><button type="button" className="button button-quiet" disabled={busy} onClick={() => void save()}>Save</button>
    <p role="status" aria-live="polite">{message}</p></div>;
}

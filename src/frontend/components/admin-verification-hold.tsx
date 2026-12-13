"use client";
import { useId, useState } from "react";

export function AdminVerificationHold({ requestId, version, held, onUpdated }: { requestId: string; version: string; held: boolean; onUpdated: () => void }) {
  const id = useId();
  const [reason, setReason] = useState("");
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);
  async function change() {
    if (!reason.trim()) { setMessage("Enter a reason for the hold change."); return; }
    setBusy(true);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch(`/api/v1/admin/verification-requests/${requestId}/retention-hold`, { method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify({ version, held: !held, reason }) });
      if (response.status === 409) { setMessage("The request changed. Refresh and try again."); return; }
      if (!response.ok) throw new Error();
      setReason(""); setMessage(held ? "Hold released." : "Hold placed."); onUpdated();
    } catch { setMessage("Unable to update the hold."); } finally { setBusy(false); }
  }
  return <div><p>Evidence retention hold: {held ? "Active" : "Not active"}.</p>
    <p>A hold prevents new evidence removal; it cannot recall removals already queued.</p>
    <label htmlFor={id}>Reason for hold change</label><textarea id={id} maxLength={1000} value={reason} onChange={event => setReason(event.target.value)} />
    <button type="button" disabled={busy} onClick={() => void change()}>{held ? "Release hold" : "Place hold"}</button><p role="status">{message}</p></div>;
}

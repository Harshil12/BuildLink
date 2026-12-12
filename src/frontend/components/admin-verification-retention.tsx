"use client";
import { useEffect, useState } from "react";

type Status = { enabled: boolean; days: number | null; held: number; eligible: number };
export function AdminVerificationRetention() {
  const [status, setStatus] = useState<Status | null>(null);
  const [message, setMessage] = useState("Loading evidence retention status…");
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/admin/verification-retention", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setStatus(await response.json() as Status); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) { setStatus(null); setMessage("Unable to load evidence retention status."); } });
    return () => controller.abort();
  }, [revision]);
  return <section><h2>Verification evidence retention</h2>
    <p>Scheduled removal applies only to rejected or revoked evidence and does not recall items already queued.</p>
    <button type="button" onClick={() => setRevision(value => value + 1)}>Refresh retention status</button>
    <p role="status">{message}</p>{status && <><p>Scheduled removal: {status.enabled ? "Enabled" : "Disabled"}</p>
      <p>Configured period: {status.days === null ? "Not configured" : `${status.days} days`}</p>
      <p>Requests on hold: {status.held} · Eligible requests with evidence: {status.eligible}</p></>}
  </section>;
}

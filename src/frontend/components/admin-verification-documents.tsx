"use client";
import { useEffect, useState } from "react";
import { actionError } from "../lib/api-errors";
type Document = { id: string };
export function AdminVerificationDocuments({ requestId, removalVersion, onRemoved }: { requestId: string; removalVersion?: string; onRemoved?: () => void }) {
  const [items, setItems] = useState<Document[]>([]);
  const [message, setMessage] = useState("Loading documents…");
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/admin/verification-requests/" + requestId + "/documents", { signal: controller.signal, cache: "no-store" })
      .then(async response => { if (!response.ok) throw new Error(); setItems(await response.json() as Document[]); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Unable to load documents."); });
    return () => controller.abort();
  }, [requestId]);
  async function remove(id: string) {
    if (!removalVersion || !reason.trim()) { setMessage("Enter a reason for removing the document."); return; }
    setBusy(true);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) { setMessage(actionError(csrfResponse.status, "Unable to obtain a security token.")); return; }
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/admin/verification-documents/" + id + "/remove", { method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify({ version: removalVersion, reason }) });
      if (response.status === 409) { setMessage("The request changed. Refresh reviewed requests and try again."); return; }
      if (!response.ok) { setMessage(actionError(response.status, "Unable to remove the document.")); return; }
      setItems(current => current.filter(item => item.id !== id)); setReason(""); setMessage("Document removal queued."); onRemoved?.();
    } catch { setMessage("Unable to remove the document."); } finally { setBusy(false); }
  }
  return <div><p role="status">{message}</p>{items.length === 0 && !message && <p>No documents uploaded.</p>}
    {removalVersion && items.length > 0 && <label>Reason for removing evidence<textarea value={reason} maxLength={1000} onChange={event => setReason(event.target.value)} /></label>}
    {items.map((item, index) => <p key={item.id}><a href={"/api/v1/admin/verification-documents/" + item.id}>Download document {index + 1}</a>{removalVersion && <> <button type="button" disabled={busy} onClick={() => remove(item.id)}>Remove document {index + 1}</button></>}</p>)}
  </div>;
}

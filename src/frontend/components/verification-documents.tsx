"use client";
import { useEffect, useState, type FormEvent } from "react";
import { clearFormValidation, validateUploadSize } from "../lib/form-validation";
import { actionError } from "../lib/api-errors";
type Document = { id: string };
export function VerificationDocuments({ requestId }: { requestId: string }) {
  const [items, setItems] = useState<Document[]>([]);
  const [message, setMessage] = useState("");
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/verification-requests/" + requestId + "/documents", { signal: controller.signal, cache: "no-store" })
      .then(async response => { if (!response.ok) throw new Error(); setItems(await response.json() as Document[]); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Unable to load documents."); });
    return () => controller.abort();
  }, [requestId]);
  async function upload(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    if (!validateUploadSize(form, "file")) return;
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) { setMessage(actionError(csrfResponse.status, "Unable to obtain a security token.")); return; }
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/verification-requests/" + requestId + "/documents", { method: "POST",
        headers: { "X-CSRF-TOKEN": csrf.token }, body: new FormData(form) });
      if (response.status === 400) { setMessage("This image could not be accepted. Use a supported JPEG or PNG within the size limit."); return; }
      if (!response.ok) { setMessage(actionError(response.status, "Unable to upload the document.")); return; }
      const document = await response.json() as Document;
      setItems(current => [...current, document]); form.reset(); setMessage("Document uploaded.");
    } catch { setMessage("Unable to upload. Use a JPEG or PNG under 5 MB."); }
  }
  async function remove(id: string) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) { setMessage(actionError(csrfResponse.status, "Unable to obtain a security token.")); return; }
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/verification-documents/" + id, { method: "DELETE", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to remove the document.")); return; }
      setItems(current => current.filter(item => item.id !== id)); setMessage("Document removed.");
    } catch { setMessage("Unable to remove the document. The request may have already been reviewed."); }
  }
  return <div><p>Documents are private and may be reviewed by platform administrators. JPEG or PNG only, up to 5 MB.</p>
    <form className="account-form" onSubmit={upload} onInput={clearFormValidation}><label>Evidence image<input name="file" type="file" accept="image/jpeg,image/png" required /></label>
      <button className="button button-quiet">Upload document</button></form>
    <p role="status" aria-live="polite">{message}</p><p>{items.length} document(s) uploaded.</p>
    {items.length > 0 && <ul>{items.map((item, index) => <li key={item.id}><a href={"/api/v1/verification-documents/" + item.id + "/mine"}>Download document {index + 1}</a>{" "}
      <button type="button" className="button button-quiet" onClick={() => void remove(item.id)}>Remove document {index + 1}</button></li>)}</ul>}
  </div>;
}

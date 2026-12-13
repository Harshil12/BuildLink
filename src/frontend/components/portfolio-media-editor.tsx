"use client";
import { useEffect, useState, type FormEvent } from "react";
import Image from "next/image";
import { clearFormValidation, validateUploadSize } from "../lib/form-validation";
import { actionError } from "../lib/api-errors";
type Media = { id: string; caption: string; isCover: boolean };
export function PortfolioMediaEditor({ projectId }: { projectId: string }) {
  const [items, setItems] = useState<Media[]>([]);
  const [message, setMessage] = useState("Loading images…");
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/portfolio-projects/" + projectId + "/media/mine", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setItems(await response.json() as Media[]); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Unable to load images."); });
    return () => controller.abort();
  }, [projectId]);
  async function upload(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    if (!validateUploadSize(form, "file")) return;
    const data = new FormData(form);
    setBusy(true); setMessage("");
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) { setMessage(actionError(csrfResponse.status, "Unable to obtain a security token.")); return; }
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/portfolio-projects/" + projectId + "/media", {
        method: "POST", headers: { "X-CSRF-TOKEN": csrf.token }, body: data });
      if (response.status === 400) { setMessage("This image could not be accepted. Use a supported JPEG or PNG within the size limit."); return; }
      if (!response.ok) { setMessage(actionError(response.status, "Unable to upload the image.")); return; }
      const media = await response.json() as Media;
      setItems(current => [...current, media]); form.reset(); setMessage("Image uploaded.");
    } catch { setMessage("Unable to upload. Use a JPEG or PNG under 5 MB and try again."); }
    finally { setBusy(false); }
  }
  async function remove(id: string) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) { setMessage(actionError(csrfResponse.status, "Unable to obtain a security token.")); return; }
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/portfolio-media/" + id, { method: "DELETE", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (!response.ok) throw new Error();
      setItems(current => current.filter(item => item.id !== id)); setMessage("Image removed.");
    } catch { setMessage("Unable to remove the image."); }
  }
  async function setCover(id: string) {
    setBusy(true);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/portfolio-media/" + id + "/cover", { method: "POST", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (!response.ok) throw new Error();
      setItems(current => current.map(item => ({ ...item, isCover: item.id === id })));
      setMessage("Cover image updated.");
    } catch { setMessage("Unable to update the cover image. Refresh and try again."); }
    finally { setBusy(false); }
  }
  return <section><h2>Project images</h2><p>JPEG or PNG, up to 5 MB. Upload only images you have permission to publish.</p>
    <form className="account-form" onSubmit={upload} onInput={clearFormValidation}><label>Image<input name="file" type="file" accept="image/jpeg,image/png" required /></label>
      <label>Caption<input name="caption" maxLength={300} /></label><button className="button button-primary" disabled={busy}>{busy ? "Uploading…" : "Upload image"}</button></form>
    <p role="status" aria-live="polite">{message}</p>
    {items.map(item => <figure key={item.id}><Image src={"/api/v1/portfolio-media/" + item.id + "/preview"} alt={item.caption || "Portfolio image"} width={800} height={600} unoptimized className="portfolio-image" />
      <figcaption>{item.caption}{item.isCover && " (cover image)"}</figcaption>
      {!item.isCover && <button type="button" className="button button-quiet" disabled={busy} onClick={() => void setCover(item.id)}>Set as cover</button>}
      <button type="button" className="button button-quiet" disabled={busy} onClick={() => void remove(item.id)}>Remove image</button></figure>)}
  </section>;
}

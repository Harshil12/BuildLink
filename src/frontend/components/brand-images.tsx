"use client";
import { useEffect, useState, type FormEvent } from "react";
import Image from "next/image";
import { clearFormValidation, validateUploadSize } from "../lib/form-validation";
import { actionError } from "../lib/api-errors";
export function BrandImages({ ownerType, ownerId }: { ownerType: "professionals" | "companies"; ownerId: string }) {
  const [kinds, setKinds] = useState<string[]>([]);
  const [message, setMessage] = useState("");
  const [revision, setRevision] = useState(0);
  const base = "/api/v1/brand-images/" + ownerType + "/" + ownerId + "/";
  useEffect(() => {
    const controller = new AbortController();
    fetch(base + "metadata", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setKinds(await response.json() as string[]); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Unable to load images."); });
    return () => controller.abort();
  }, [base]);
  async function upload(event: FormEvent<HTMLFormElement>, kind: string) {
    event.preventDefault(); const form = event.currentTarget;
    if (!validateUploadSize(form, "file")) return;
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch(base + kind, { method: "POST", headers: { "X-CSRF-TOKEN": csrf.token }, body: new FormData(form) });
      if (response.status === 400) { setMessage("This image could not be accepted. Use a supported JPEG or PNG within the size limit."); return; }
      if (!response.ok) { setMessage(actionError(response.status, "Unable to upload the image.")); return; }
      setKinds(current => Array.from(new Set([...current, kind]))); setRevision(Date.now()); form.reset(); setMessage("Image saved.");
    } catch { setMessage("Unable to upload. Use a JPEG or PNG under 5 MB."); }
  }
  async function remove(kind: string) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch(base + kind, { method: "DELETE", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to remove the image.")); return; }
      setKinds(current => current.filter(item => item !== kind)); setMessage("Image removed.");
    } catch { setMessage("Unable to remove the image."); }
  }
  return <section><h2>Profile images</h2><p>JPEG or PNG, up to 5 MB. Upload only images you have permission to use.</p>
    <p role="status" aria-live="polite">{message}</p>
    {(ownerType === "professionals" ? ["photo", "cover"] : ["logo", "cover"]).map(kind =>
      <div key={kind}><h3>{kind === "photo" ? "Profile photo" : kind === "logo" ? "Company logo" : "Cover image"}</h3>
        {kinds.includes(kind) && <><Image src={base + kind + "?v=" + revision} alt={kind} width={800} height={600} unoptimized className="portfolio-image" />
          <button type="button" className="button button-quiet" onClick={() => void remove(kind)}>Remove</button></>}
        <form className="account-form" onSubmit={event => void upload(event, kind)} onInput={clearFormValidation}><label>Image<input type="file" name="file" required accept="image/jpeg,image/png" /></label>
          <button className="button button-quiet">{kinds.includes(kind) ? "Replace image" : "Upload image"}</button></form>
      </div>)}
  </section>;
}

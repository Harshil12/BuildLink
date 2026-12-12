"use client";
import { useEffect, useState, type FormEvent } from "react";
import { clearFormValidation, validateRequiredText } from "../lib/form-validation";
type Collaborator = { id: string; name: string; role: string; version: string };
export function ProjectCollaborators({ projectId }: { projectId: string }) {
  const [items, setItems] = useState<Collaborator[]>([]);
  const [selected, setSelected] = useState<Collaborator | null>(null);
  const [message, setMessage] = useState("Loading collaborators…");
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/portfolio-projects/" + projectId + "/collaborators/mine", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setItems(await response.json() as Collaborator[]); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Unable to load collaborators."); });
    return () => controller.abort();
  }, [projectId]);
  async function change(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); const form = event.currentTarget; if (!validateRequiredText(form)) return; const data = new FormData(form);
    try {
      const tokenResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" }); if (!tokenResponse.ok) throw new Error();
      const token = await tokenResponse.json() as { token: string };
      const url = selected ? "/api/v1/portfolio-collaborators/" + selected.id : "/api/v1/portfolio-projects/" + projectId + "/collaborators";
      const response = await fetch(url, { method: selected ? "PUT" : "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": token.token },
        body: JSON.stringify({ name: data.get("name"), role: data.get("role"), ...(selected ? { version: selected.version } : {}) }) });
      if (!response.ok) throw new Error();
      const saved = await response.json() as Collaborator;
      setItems(current => [...current.filter(item => item.id !== saved.id), saved]); setSelected(null); form.reset(); setMessage("Collaborator saved.");
    } catch { setMessage("Unable to save the collaborator. Refresh and try again."); }
  }
  async function remove(item: Collaborator) {
    try {
      const tokenResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" }); if (!tokenResponse.ok) throw new Error();
      const token = await tokenResponse.json() as { token: string };
      const response = await fetch("/api/v1/portfolio-collaborators/" + item.id, { method: "DELETE", headers: { "X-CSRF-TOKEN": token.token } });
      if (!response.ok) throw new Error();
      setItems(current => current.filter(entry => entry.id !== item.id)); setSelected(null); setMessage("Collaborator removed.");
    } catch { setMessage("Unable to remove the collaborator."); }
  }
  return <section><h2>Project collaborators</h2><p>Only add names and roles you have permission to publish.</p>
    <p role="status" aria-live="polite">{message}</p><label>Collaborator<select value={selected?.id ?? ""} onChange={event => setSelected(items.find(item => item.id === event.target.value) ?? null)}>
      <option value="">Add a collaborator</option>{items.map(item => <option key={item.id} value={item.id}>{item.name} · {item.role}</option>)}</select></label>
    <form key={selected?.id ?? "new"} className="account-form" onSubmit={change} onInput={clearFormValidation}><label>Name<input name="name" maxLength={160} required defaultValue={selected?.name} /></label>
      <label>Role<input name="role" maxLength={160} required defaultValue={selected?.role} /></label><button className="button button-quiet">{selected ? "Save collaborator" : "Add collaborator"}</button></form>
    {selected && <button type="button" className="button button-quiet" onClick={() => void remove(selected)}>Remove collaborator</button>}
  </section>;
}

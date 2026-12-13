"use client";
import { useEffect, useState, type FormEvent } from "react";
import { TaxonomyPicker } from "./taxonomy-picker";
type Selection = { version: string; skills: string[] };
export function JobSkills({ companyId, jobId, jobVersion, onVersion }: { companyId: string; jobId: string; jobVersion: string; onVersion: (version: string) => void }) {
  const [selected, setSelected] = useState<Selection | null>(null);
  const [message, setMessage] = useState("Loading job skills…");
  const endpoint = "/api/v1/companies/" + companyId + "/jobs/" + jobId + "/skills";
  useEffect(() => {
    const controller = new AbortController();
    fetch(endpoint, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setSelected(await response.json() as Selection); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Unable to load job skills."); });
    return () => controller.abort();
  }, [endpoint, jobVersion]);
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (!selected) return;
    const skills = selected.skills;
    try {
      const tokenResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" }); if (!tokenResponse.ok) throw new Error();
      const token = await tokenResponse.json() as { token: string };
      const response = await fetch(endpoint, { method: "PUT", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": token.token }, body: JSON.stringify({ version: selected.version, skills }) });
      if (!response.ok) throw new Error();
      const saved = await response.json() as Selection; setSelected(saved); onVersion(saved.version); setMessage("Job skills saved.");
    } catch { setMessage("Unable to save skills. The job may have changed; refresh and try again."); }
  }
  return <section><h2>Searchable job skills</h2><p>Select applicable skills. The written job requirements remain available separately.</p>
    <p role="status" aria-live="polite">{message}</p>{selected && <form key={selected.version} className="account-form" onSubmit={save}><TaxonomyPicker kind="skills" label="Skills" selected={selected.skills} onChange={skills => setSelected({ ...selected, skills })} />
      <button className="button button-quiet">Save job skills</button></form>}</section>;
}

"use client";
import { useEffect, useState, type FormEvent } from "react";
import { TaxonomyPicker } from "./taxonomy-picker";
type Selection = { version: string; specialisations: string[] };
export function CompanySpecialisations({ companyId, companyVersion, onVersion }: { companyId: string; companyVersion: string; onVersion: (version: string) => void }) {
  const [selection, setSelection] = useState<Selection | null>(null);
  const [message, setMessage] = useState("Loading specialisations…");
  const endpoint = "/api/v1/companies/" + companyId + "/specialisations";
  useEffect(() => {
    const controller = new AbortController();
    fetch(endpoint + "/mine", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setSelection(await response.json() as Selection); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Only company owners and administrators can manage specialisations."); });
    return () => controller.abort();
  }, [endpoint, companyVersion]);
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (!selection) return;
    const specialisations = selection.specialisations;
    try {
      const tokenResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" }); if (!tokenResponse.ok) throw new Error();
      const token = await tokenResponse.json() as { token: string };
      const response = await fetch(endpoint, { method: "PUT", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": token.token }, body: JSON.stringify({ version: selection.version, specialisations }) });
      if (!response.ok) throw new Error();
      const saved = await response.json() as Selection; setSelection(saved); onVersion(saved.version); setMessage("Specialisations saved.");
    } catch { setMessage("Unable to save specialisations. Refresh and try again."); }
  }
  return <section><h2>Company specialisations</h2><p role="status" aria-live="polite">{message}</p>{selection && <form key={selection.version} className="account-form" onSubmit={save}>
    <TaxonomyPicker kind="specialisations" label="Specialisations" selected={selection.specialisations} onChange={specialisations => setSelection({ ...selection, specialisations })} />
    <button className="button button-quiet">Save specialisations</button></form>}</section>;
}

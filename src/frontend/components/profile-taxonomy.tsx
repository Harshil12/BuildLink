"use client";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { TaxonomyPicker } from "./taxonomy-picker";
type Option = { id: string; name: string };
type Selection = { categoryId: string; version: string; specialisations: string[]; skills: string[]; additionalCategories: string[] };
export function ProfileTaxonomy() {
  const [selection, setSelection] = useState<Selection | null>(null);
  const [categories, setCategories] = useState<Option[]>([]);
  const [message, setMessage] = useState("Loading skills and specialisations…");
  useEffect(() => {
    const controller = new AbortController();
    async function load() {
      const profileResponse = await fetch("/api/v1/profile-taxonomy/mine", { cache: "no-store", signal: controller.signal });
      if (!profileResponse.ok) throw new Error();
      const profile = await profileResponse.json() as Selection;
      const categoryResponse = await fetch("/api/v1/professional-categories", { cache: "no-store", signal: controller.signal });
      if (!categoryResponse.ok) throw new Error();
      setSelection(profile); setCategories(await categoryResponse.json() as Option[]); setMessage("");
    }
    void load().catch(() => { if (!controller.signal.aborted) setMessage("Sign in and create a professional profile first."); });
    return () => controller.abort();
  }, []);
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selection) return;
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const selectedSpecialisations = selection.specialisations;
      const selectedSkills = selection.skills;
      const response = await fetch("/api/v1/profile-taxonomy/mine", { method: "PUT",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify({ version: selection.version, specialisations: selectedSpecialisations, skills: selectedSkills }) });
      if (response.status === 409) { setMessage("Your profile changed elsewhere. Refresh before saving."); return; }
      if (!response.ok) throw new Error();
      const result = await response.json() as { version: string };
      setSelection({ ...selection, version: result.version, specialisations: selectedSpecialisations, skills: selectedSkills });
      setMessage("Skills and specialisations saved.");
    } catch { setMessage("Unable to save. Please try again."); }
  }
  async function saveCategories(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selection) return;
    const selected = new FormData(event.currentTarget).getAll("categories").map(String);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/profile-categories/mine", { method: "PUT", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify({ version: selection.version, categories: selected }) });
      if (response.status === 409) { setMessage("Your profile changed elsewhere. Refresh before saving."); return; }
      if (!response.ok) throw new Error();
      const result = await response.json() as { version: string };
      setSelection({ ...selection, version: result.version, additionalCategories: selected }); setMessage("Additional professions saved.");
    } catch { setMessage("Unable to save additional professions."); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Professional account</p><h1>Skills and specialisations</h1>
      <p role="status" aria-live="polite">{message}</p>{selection && <><form className="account-form" onSubmit={saveCategories}>
        <fieldset><legend>Additional professions</legend><p>Your primary profession is selected on your profile.</p>
          {categories.filter(option => option.id !== selection.categoryId).map(option => <label className="checkbox-label" key={option.id}><input type="checkbox" name="categories" value={option.id} defaultChecked={selection.additionalCategories.includes(option.id)} /> {option.name}</label>)}</fieldset>
        <button className="button button-primary">Save additional professions</button></form>
      <form className="account-form" onSubmit={save}>
        <TaxonomyPicker kind="specialisations" label="Specialisations" categoryId={selection.categoryId} selected={selection.specialisations} onChange={specialisations => setSelection({ ...selection, specialisations })} />
        <TaxonomyPicker kind="skills" label="Skills" selected={selection.skills} onChange={skills => setSelection({ ...selection, skills })} />
        <button className="button button-primary">Save selections</button></form></>}
      <p><Link href="/account/profile">Back to profile</Link></p>
    </section></main>;
}

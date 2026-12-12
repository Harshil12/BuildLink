"use client";

import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { clearFormValidation, validateHttpUrl, validateRequiredText } from "../lib/form-validation";
import { actionError } from "../lib/api-errors";
import { BrandImages } from "./brand-images";
import type { ProfessionalProfile } from "../lib/api-contracts";

type Category = { id: string; name: string };

export function ProfileEditor() {
  const [categories, setCategories] = useState<Category[]>([]);
  const [profile, setProfile] = useState<ProfessionalProfile | null>(null);
  const [status, setStatus] = useState("Loading your profile…");
  const [ready, setReady] = useState(false);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    const controller = new AbortController();
    async function load() {
      try {
        const [categoryResponse, profileResponse] = await Promise.all([
          fetch("/api/v1/professional-categories", { signal: controller.signal }),
          fetch("/api/v1/professional-profile/me", { signal: controller.signal, cache: "no-store" }),
        ]);
        if (profileResponse.status === 401) { setStatus("Please sign in to edit your profile."); return; }
        if (!categoryResponse.ok || (!profileResponse.ok && profileResponse.status !== 404)) throw new Error();
        setCategories(await categoryResponse.json() as Category[]);
        if (profileResponse.ok) setProfile(await profileResponse.json() as ProfessionalProfile);
        setStatus("");
        setReady(true);
      } catch {
        if (!controller.signal.aborted) setStatus("Unable to load your profile. Please refresh and try again.");
      }
    }
    void load();
    return () => controller.abort();
  }, []);

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!validateRequiredText(event.currentTarget) || !validateHttpUrl(event.currentTarget, "website")) return;
    setBusy(true);
    setStatus("");
    const data = new FormData(event.currentTarget);
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (csrfResponse.status === 429) { setStatus("Too many requests. Wait a minute, then try saving again; your entries are still here."); return; }
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/professional-profile/me", {
        method: "PUT",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify({
          categoryId: data.get("categoryId"), fullName: data.get("fullName"),
          headline: data.get("headline"), city: data.get("city"), biography: data.get("biography"),
          website: data.get("website"),
          state: data.get("state"), country: data.get("country"), yearsExperience: data.get("yearsExperience") ? Number(data.get("yearsExperience")) : null,
          employmentAvailable: data.get("employmentAvailable") === "on", freelanceAvailable: data.get("freelanceAvailable") === "on",
          projectAvailable: data.get("projectAvailable") === "on",
          acceptsEnquiries: data.get("acceptsEnquiries") === "on",
          preferredEnquiryContact: data.get("preferredEnquiryContact"),
          isPublished: data.get("isPublished") === "on", version: profile?.version ?? null,
        }),
      });
      if (response.status === 409) { setStatus("Your profile changed elsewhere. Refresh before saving again."); return; }
      if (response.status === 401) { setStatus("Your session has ended. Sign in and try again."); return; }
      if (!response.ok) { setStatus(actionError(response.status, "Unable to save your profile. Please try again.")); return; }
      setProfile(await response.json() as ProfessionalProfile);
      setStatus("Profile saved.");
    } catch {
      setStatus("Unable to save your profile. Check your details and try again.");
    } finally { setBusy(false); }
  }

  return <main className="account-page">
    <Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel">
      <p className="eyebrow">Professional account</p><h1>Your profile</h1>
      <p>Choose whether your profile is public. Drafts are visible only to you.</p>
      <p role="status" aria-live="polite">{status}</p>
      {!ready && <Link href="/login">Sign in</Link>}
      {ready && <form className="account-form" onSubmit={save} onInput={clearFormValidation}>
        <label>Full name<input name="fullName" required maxLength={120} defaultValue={profile?.fullName} /></label>
        <label>Profession<select name="categoryId" required defaultValue={profile?.categoryId ?? ""}>
          <option value="" disabled>Select a profession</option>
          {categories.map(category => <option key={category.id} value={category.id}>{category.name}</option>)}
        </select></label>
        <label>Headline<input name="headline" required maxLength={160} defaultValue={profile?.headline} /></label>
        <label>City<input name="city" required maxLength={100} defaultValue={profile?.city} /></label>
        <label>State<input name="state" maxLength={100} defaultValue={profile?.state ?? "Maharashtra"} /></label>
        <label>Country<input name="country" maxLength={100} defaultValue={profile?.country ?? "India"} /></label>
        <label>Years of experience<input name="yearsExperience" type="number" min={0} max={80} defaultValue={profile?.yearsExperience ?? ""} /></label>
        <label>Biography<textarea name="biography" maxLength={3000} rows={6} defaultValue={profile?.biography} /></label>
        <label>Website (optional, shown publicly)<input name="website" type="url" maxLength={500} defaultValue={profile?.website ?? ""} placeholder="https://" /></label>
        <label className="checkbox-label"><input name="employmentAvailable" type="checkbox" defaultChecked={profile?.employmentAvailable} /> Open to employment</label>
        <label className="checkbox-label"><input name="freelanceAvailable" type="checkbox" defaultChecked={profile?.freelanceAvailable} /> Available for freelance work</label>
        <label className="checkbox-label"><input name="projectAvailable" type="checkbox" defaultChecked={profile?.projectAvailable} /> Available for projects</label>
        <label className="checkbox-label"><input name="acceptsEnquiries" type="checkbox" defaultChecked={profile?.acceptsEnquiries ?? true} /> Accept new client enquiries</label>
        <label>How you prefer to respond to enquiries<select name="preferredEnquiryContact" defaultValue={profile?.preferredEnquiryContact ?? "Any"}><option value="Any">No preference</option><option value="Email">Email</option><option value="Phone">Phone</option></select></label>
        <p className="form-hint">Shown on your public profile. Enquirers can choose how they prefer to be contacted; your own contact details remain private.</p>
        <label className="checkbox-label"><input name="isPublished" type="checkbox" defaultChecked={profile?.isPublished} /> Make my profile public</label>
        <button className="button button-primary" disabled={busy}>{busy ? "Saving…" : "Save profile"}</button>
      </form>}
      {profile?.isPublished && <p><Link href={"/professionals/" + profile.slug}>View public profile</Link></p>}
      {profile && <p><Link href="/account/profile/details">Manage qualifications, experience and skills</Link></p>}
      {profile && <p><Link href="/account/profile/taxonomy">Choose skills and specialisations</Link></p>}
      {profile && <BrandImages ownerType="professionals" ownerId={profile.id} />}
    </section>
  </main>;
}

"use client";

import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { clearFormValidation, validateHttpUrl, validatePhone, validateRequiredText } from "../lib/form-validation";
import { actionError } from "../lib/api-errors";
import { CompanyMembers } from "./company-members";
import { CompanyLocations } from "./company-locations";
import { BrandImages } from "./brand-images";
import { CompanySpecialisations } from "./company-specialisations";
import type { Company } from "../lib/api-contracts";

export function CompanyEditor() {
  const [companies, setCompanies] = useState<Company[]>([]);
  const [selected, setSelected] = useState<Company | null>(null);
  const [ready, setReady] = useState(false);
  const [busy, setBusy] = useState(false);
  const [status, setStatus] = useState("Loading companies…");

  useEffect(() => {
    const controller = new AbortController();
    async function load() {
      try {
        const response = await fetch("/api/v1/companies/mine", { cache: "no-store", signal: controller.signal });
        if (response.status === 401) { setStatus("Sign in to manage a company."); return; }
        if (!response.ok) throw new Error();
        setCompanies(await response.json() as Company[]);
        setStatus("");
        setReady(true);
      } catch { if (!controller.signal.aborted) setStatus("Unable to load companies. Please try again."); }
    }
    void load();
    return () => controller.abort();
  }, []);

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!validateRequiredText(event.currentTarget) || !validatePhone(event.currentTarget, "publicPhone") || !validateHttpUrl(event.currentTarget, "website")) return;
    const data = new FormData(event.currentTarget);
    setBusy(true);
    setStatus("");
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (csrfResponse.status === 429) { setStatus("Too many requests. Wait a minute, then try saving again; your entries are still here."); return; }
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/companies" + (selected ? "/" + selected.id : ""), {
        method: selected ? "PUT" : "POST",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token },
        body: JSON.stringify({ name: data.get("name"), city: data.get("city"), description: data.get("description"), companyType: data.get("companyType"),
          foundedYear: data.get("foundedYear") ? Number(data.get("foundedYear")) : null, employeeRange: data.get("employeeRange"),
          services: data.get("services"), website: data.get("website"), publicEmail: data.get("publicEmail"), publicPhone: data.get("publicPhone"), acceptsEnquiries: data.get("acceptsEnquiries") === "on",
          ...(selected ? { isPublished: data.get("isPublished") === "on", version: selected.version } : {}) }),
      });
      if (response.status === 409) { setStatus("This company changed elsewhere. Refresh before saving."); return; }
      if (!response.ok) { setStatus(actionError(response.status, "Unable to save the company. Please try again.")); return; }
      const saved = await response.json() as Company;
      setCompanies(current => [...current.filter(item => item.id !== saved.id), saved]);
      setSelected(saved);
      setStatus("Company saved.");
    } catch { setStatus("Unable to save. Please check your details or sign in again."); }
    finally { setBusy(false); }
  }

  return <main className="account-page">
    <Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel">
      <p className="eyebrow">Company account</p><h1>Companies</h1>
      <p role="status" aria-live="polite">{status}</p>
      {!ready && <Link href="/login">Sign in</Link>}
      {ready && <>
        <label>Choose a company<select value={selected?.id ?? ""} onChange={event => setSelected(companies.find(item => item.id === event.target.value) ?? null)}>
          <option value="">Create a company</option>
          {companies.map(company => <option value={company.id} key={company.id}>{company.name}</option>)}
        </select></label>
        <form className="account-form" key={selected?.id ?? "new"} onSubmit={save} onInput={clearFormValidation}>
          <label>Company name<input name="name" defaultValue={selected?.name} required maxLength={160} /></label>
          <label>City<input name="city" defaultValue={selected?.city} required maxLength={100} /></label>
          <label>Company type<input name="companyType" defaultValue={selected?.companyType} maxLength={100} /></label>
          <label>Founded year<input name="foundedYear" type="number" min={1800} max={2100} defaultValue={selected?.foundedYear ?? ""} /></label>
          <label>Employee count range<input name="employeeRange" defaultValue={selected?.employeeRange} maxLength={100} /></label>
          <label>Services<input name="services" defaultValue={selected?.services} maxLength={1000} /></label>
          <label>Website<input name="website" type="url" defaultValue={selected?.website} maxLength={500} placeholder="https://" /></label>
          <label>Public business email (optional)<input name="publicEmail" type="email" defaultValue={selected?.publicEmail ?? ""} maxLength={256} /></label>
          <label>Public business phone (optional)<input name="publicPhone" type="tel" defaultValue={selected?.publicPhone ?? ""} maxLength={30} aria-describedby="business-phone-guidance" /></label>
          <p className="form-hint" id="business-phone-guidance">Use at least 7 digits; spaces, +, - and parentheses are allowed.</p>
          <p className="form-hint">The business contact details above are visible to everyone when the company is published.</p>
          <label>Description<textarea name="description" defaultValue={selected?.description} maxLength={3000} rows={6} /></label>
          <label className="checkbox-label"><input type="checkbox" name="acceptsEnquiries" defaultChecked={selected?.acceptsEnquiries ?? true} /> Accept new client enquiries</label>
          {selected && <label className="checkbox-label"><input type="checkbox" name="isPublished" defaultChecked={selected.isPublished} /> Make this company public</label>}
          <button className="button button-primary" disabled={busy}>{busy ? "Saving…" : selected ? "Save company" : "Create draft"}</button>
        </form>
        {selected?.isPublished && <p><Link href={"/companies/" + selected.slug}>View public company</Link></p>}
        {selected && <CompanyMembers key={"members-" + selected.id} companyId={selected.id} />}
        {selected && <CompanyLocations key={"locations-" + selected.id} companyId={selected.id} />}
        {selected && <CompanySpecialisations key={"specialisations-" + selected.id} companyId={selected.id} companyVersion={selected.version} onVersion={version => {
          setSelected(current => current?.id === selected.id ? { ...current, version } : current);
          setCompanies(current => current.map(company => company.id === selected.id ? { ...company, version } : company));
        }} />}
        {selected && <BrandImages key={"images-" + selected.id} ownerType="companies" ownerId={selected.id} />}
      </>}
    </section>
  </main>;
}

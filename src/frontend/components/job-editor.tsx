"use client";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { ApplicantList } from "./applicant-list";
import { JobSkills } from "./job-skills";
import { clearFormValidation, validateRange, validateRequiredText } from "../lib/form-validation";
import { actionError } from "../lib/api-errors";
type Company = { id: string; name: string };
type Job = { id: string; slug: string; title: string; description: string; city: string; countryCode: string | null; employmentType: string; workArrangement: string; categoryId: string | null; minExperience: number | null; maxExperience: number | null; salaryMin: number | null; salaryMax: number | null; salaryVisible: boolean; applicationDeadline: string | null; requiredQualifications: string | null; requiredSkills: string | null; applicationInstructions: string | null; openings: number | null; isPublished: boolean; version: string };
type Category = { id: string; name: string };
const types = ["Full-time", "Part-time", "Internship", "Contract", "Freelance"];
export function JobEditor() {
  const [companies, setCompanies] = useState<Company[]>([]);
  const [categories, setCategories] = useState<Category[]>([]);
  const [companyId, setCompanyId] = useState("");
  const [jobs, setJobs] = useState<Job[]>([]);
  const [selected, setSelected] = useState<Job | null>(null);
  const [status, setStatus] = useState("Loading companies…");
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/companies/mine", { signal: controller.signal, cache: "no-store" })
      .then(async response => { if (!response.ok) throw new Error(); setCompanies(await response.json() as Company[]); setStatus(""); })
      .catch(() => { if (!controller.signal.aborted) setStatus("Sign in to manage jobs."); });
    return () => controller.abort();
  }, []);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/professional-categories", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setCategories(await response.json() as Category[]); })
      .catch(() => { if (!controller.signal.aborted) setStatus("Unable to load professional categories."); });
    return () => controller.abort();
  }, []);
  useEffect(() => {
    if (!companyId) return;
    const controller = new AbortController();
    fetch("/api/v1/companies/" + companyId + "/jobs", { signal: controller.signal, cache: "no-store" })
      .then(async response => { if (!response.ok) throw new Error(); setJobs(await response.json() as Job[]); setStatus(""); })
      .catch(() => { if (!controller.signal.aborted) setStatus("Unable to load jobs."); });
    return () => controller.abort();
  }, [companyId]);
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!validateRequiredText(event.currentTarget) || !validateRange(event.currentTarget, "minExperience", "maxExperience", "Maximum experience") || !validateRange(event.currentTarget, "salaryMin", "salaryMax", "Maximum salary")) return;
    const data = new FormData(event.currentTarget);
    setBusy(true); setStatus("");
    try {
      const tokenResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (tokenResponse.status === 429) { setStatus("Too many requests. Wait a minute, then try saving again; your entries are still here."); return; }
      if (!tokenResponse.ok) throw new Error();
      const token = await tokenResponse.json() as { token: string };
      const response = await fetch("/api/v1/companies/" + companyId + "/jobs" + (selected ? "/" + selected.id : ""), {
        method: selected ? "PUT" : "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": token.token },
        body: JSON.stringify({ title: data.get("title"), description: data.get("description"), city: data.get("city"), countryCode: data.get("countryCode"),
          employmentType: data.get("employmentType"), workArrangement: data.get("workArrangement"), categoryId: data.get("categoryId") || null,
          minExperience: data.get("minExperience") ? Number(data.get("minExperience")) : null, maxExperience: data.get("maxExperience") ? Number(data.get("maxExperience")) : null,
          salaryMin: data.get("salaryMin") ? Number(data.get("salaryMin")) : null, salaryMax: data.get("salaryMax") ? Number(data.get("salaryMax")) : null,
          salaryVisible: data.get("salaryVisible") === "on", applicationDeadline: data.get("applicationDeadline") || null,
          requiredQualifications: data.get("requiredQualifications"), requiredSkills: data.get("requiredSkills"), applicationInstructions: data.get("applicationInstructions"), openings: data.get("openings") ? Number(data.get("openings")) : null,
          ...(selected ? { isPublished: data.get("isPublished") === "on", version: selected.version } : {}) }),
      });
      if (response.status === 409) { setStatus("This job changed elsewhere. Refresh before saving."); return; }
      if (!response.ok) { setStatus(actionError(response.status, "Unable to save the job. Please try again.")); return; }
      const job = await response.json() as Job;
      setJobs(current => [...current.filter(item => item.id !== job.id), job]); setSelected(job); setStatus("Job saved.");
    } catch { setStatus("Unable to save the job. Check your details and session."); }
    finally { setBusy(false); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Company account</p><h1>Manage jobs</h1>
      <p>Jobs are visible only when both the job and its company are published.</p><p role="status" aria-live="polite">{status}</p>
      <label>Company<select value={companyId} onChange={event => { setCompanyId(event.target.value); setSelected(null); setJobs([]); }}>
        <option value="">Select a company</option>{companies.map(company => <option key={company.id} value={company.id}>{company.name}</option>)}</select></label>
      {companyId && <><label>Job<select value={selected?.id ?? ""} onChange={event => setSelected(jobs.find(job => job.id === event.target.value) ?? null)}>
        <option value="">Create a job</option>{jobs.map(job => <option key={job.id} value={job.id}>{job.title}</option>)}</select></label>
        <form key={selected?.id ?? "new"} className="account-form" onSubmit={save} onInput={clearFormValidation}>
          <label>Title<input name="title" defaultValue={selected?.title} required maxLength={160} /></label>
          <label>City<input name="city" defaultValue={selected?.city} required maxLength={100} /></label>
          <label>Country code (optional)<input name="countryCode" defaultValue={selected?.countryCode ?? ""} maxLength={2} pattern="[A-Za-z]{2}" placeholder="IN" /></label>
          <p className="form-hint">Use the two-letter country code for the job location, such as IN for India.</p>
          <label>Employment type<select name="employmentType" defaultValue={selected?.employmentType ?? "Full-time"}>{types.map(type => <option key={type}>{type}</option>)}</select></label>
          <label>Work arrangement<select name="workArrangement" defaultValue={selected?.workArrangement ?? "On-site"}><option>On-site</option><option>Hybrid</option><option>Remote</option></select></label>
          <label>Profession<select name="categoryId" defaultValue={selected?.categoryId ?? ""}><option value="">Any profession</option>{categories.map(category => <option key={category.id} value={category.id}>{category.name}</option>)}</select></label>
          <label>Minimum experience (years)<input name="minExperience" type="number" min={0} max={80} defaultValue={selected?.minExperience ?? ""} /></label>
          <label>Maximum experience (years)<input name="maxExperience" type="number" min={0} max={80} defaultValue={selected?.maxExperience ?? ""} /></label>
          <label>Minimum salary (INR)<input name="salaryMin" type="number" min={0} max={999999999999.99} step="0.01" defaultValue={selected?.salaryMin ?? ""} /></label>
          <label>Maximum salary (INR)<input name="salaryMax" type="number" min={0} max={999999999999.99} step="0.01" defaultValue={selected?.salaryMax ?? ""} /></label>
          <label className="checkbox-label"><input name="salaryVisible" type="checkbox" defaultChecked={selected?.salaryVisible} /> Show salary publicly</label>
          <label>Application deadline<input name="applicationDeadline" type="date" defaultValue={selected?.applicationDeadline ?? ""} /></label>
          <label>Number of openings (optional)<input name="openings" type="number" min={1} max={10000} defaultValue={selected?.openings ?? ""} /></label>
          <label>Required qualifications (optional)<textarea name="requiredQualifications" rows={3} maxLength={3000} defaultValue={selected?.requiredQualifications ?? ""} /></label>
          <label>Required skills (optional)<textarea name="requiredSkills" rows={3} maxLength={3000} defaultValue={selected?.requiredSkills ?? ""} /></label>
          <label>Application instructions (optional)<textarea name="applicationInstructions" rows={3} maxLength={3000} defaultValue={selected?.applicationInstructions ?? ""} /></label>
          <label>Description<textarea name="description" defaultValue={selected?.description} required maxLength={10000} rows={8} /></label>
          {selected && <label className="checkbox-label"><input name="isPublished" type="checkbox" defaultChecked={selected.isPublished} /> Publish this job</label>}
          <button className="button button-primary" disabled={busy}>{busy ? "Saving…" : selected ? "Save job" : "Create draft"}</button>
        </form>{selected?.isPublished && <p><Link href={"/jobs/" + selected.slug}>View published job</Link></p>}
        {selected && <JobSkills key={"skills-" + selected.id} companyId={companyId} jobId={selected.id} jobVersion={selected.version} onVersion={version => {
          setSelected(current => current?.id === selected.id ? { ...current, version } : current);
          setJobs(current => current.map(job => job.id === selected.id ? { ...job, version } : job));
        }} />}
        {selected && <ApplicantList key={"applicants-" + selected.id} companyId={companyId} jobId={selected.id} />}</>}
      <p><Link href="/account/companies">Manage companies</Link></p>
    </section></main>;
}

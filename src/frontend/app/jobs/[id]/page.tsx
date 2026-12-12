import Link from "next/link";
import { notFound } from "next/navigation";
import { ApplyForm } from "../../../components/apply-form";
import { SaveButton } from "../../../components/save-button";
import { ReportForm } from "../../../components/report-form";
import type { Metadata } from "next";
import { siteOrigin } from "../../../lib/site";
type Job = { id: string; slug: string; title: string; companyId: string; companyName: string; city: string; countryCode: string | null; publishedAtUtc: string | null; employmentType: string; workArrangement: string; description: string; minExperience: number | null; maxExperience: number | null; salaryMin: number | null; salaryMax: number | null; applicationDeadline: string | null; requiredQualifications: string | null; requiredSkills: string | null; applicationInstructions: string | null; openings: number | null };
function escapeHtml(value: string): string { return value.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;").replace(/'/g, "&#39;"); }
export const dynamic = "force-dynamic";
export async function generateMetadata({ params }: { params: Promise<{ id: string }> }): Promise<Metadata> {
  const { id } = await params;
  if (!/^[a-zA-Z0-9-]{1,100}$/.test(id)) return { title: "Job" };
  try {
    const response = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/jobs/" + id, { cache: "no-store" });
    if (!response.ok) return { title: "Job", robots: { index: false } };
    const job = await response.json() as Job;
    const title = job.title + " at " + job.companyName;
    const description = job.description.slice(0, 160);
    const origin = siteOrigin();
    return { title, description, openGraph: { title, description }, ...(origin ? { alternates: { canonical: origin + "/jobs/" + job.slug } } : {}) };
  } catch { return { title: "Job", robots: { index: false } }; }
}
export default async function JobPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!/^[a-zA-Z0-9-]{1,100}$/.test(id)) notFound();
  const response = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/jobs/" + id, { cache: "no-store" });
  if (response.status === 404) notFound();
  if (!response.ok) throw new Error("Unable to load job.");
  const job = await response.json() as Job;
  const skillsResponse = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/jobs/" + job.id + "/skills", { cache: "no-store" });
  const skills = skillsResponse.ok ? await skillsResponse.json() as { id: string; name: string }[] : null;
  const origin = siteOrigin();
  const isOpen = !job.applicationDeadline || job.applicationDeadline >= new Date().toISOString().slice(0, 10);
  const experience = job.minExperience !== null || job.maxExperience !== null ? "Experience: " + (job.minExperience ?? 0) + "–" + (job.maxExperience ?? "more") + " years" : null;
  const description = [job.description, job.requiredQualifications, job.requiredSkills, skills?.length ? "Searchable skills: " + skills.map(skill => skill.name).join(", ") : null, experience, job.applicationInstructions].filter((part): part is string => !!part).map(part => "<p>" + escapeHtml(part).replace(/\n/g, "<br>") + "</p>").join("");
  const jobPosting = origin && isOpen && job.publishedAtUtc && job.countryCode && /^[A-Z]{2}$/.test(job.countryCode) && job.workArrangement !== "Remote" ? {
    "@context": "https://schema.org", "@type": "JobPosting", title: job.title, description,
    datePosted: job.publishedAtUtc, hiringOrganization: { "@type": "Organization", name: job.companyName, sameAs: origin + "/companies/" + job.companyId },
    jobLocation: { "@type": "Place", address: { "@type": "PostalAddress", addressLocality: job.city, addressCountry: job.countryCode } },
    ...(job.applicationDeadline ? { validThrough: job.applicationDeadline + "T23:59:59Z" } : {}),
  } : null;
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    {jobPosting && <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: JSON.stringify(jobPosting).replace(/</g, "\\u003c") }} />}
    <article className="account-panel"><p className="eyebrow">Job opportunity</p><h1>{job.title}</h1>
      <p><Link href={"/companies/" + job.companyId}>{job.companyName}</Link> · {job.city} · {job.employmentType} · {job.workArrangement}</p>
      {(job.minExperience !== null || job.maxExperience !== null) && <p>Experience: {job.minExperience ?? 0}–{job.maxExperience ?? "more"} years</p>}
      {(job.salaryMin !== null || job.salaryMax !== null) && <p>Salary range (INR): {job.salaryMin?.toLocaleString("en-IN") ?? "Not specified"} – {job.salaryMax?.toLocaleString("en-IN") ?? "Not specified"}</p>}
      {job.applicationDeadline && <p>Application deadline: {job.applicationDeadline}</p>}
      {job.openings !== null && <p>Openings: {job.openings}</p>}
      <SaveButton kind="jobs" id={job.id} /><h2>About the role</h2><p className="profile-biography">{job.description}</p>
      {job.requiredQualifications && <><h2>Required qualifications</h2><p className="profile-biography">{job.requiredQualifications}</p></>}
      {job.requiredSkills && <><h2>Required skills</h2><p className="profile-biography">{job.requiredSkills}</p></>}
      {skills && skills.length > 0 && <p>Searchable skills: {skills.map(skill => skill.name).join(", ")}</p>}
      {skills === null && <p>Searchable skills are temporarily unavailable.</p>}
      {job.applicationInstructions && <><h2>Application instructions</h2><p className="profile-biography">{job.applicationInstructions}</p></>}
      {job.applicationDeadline && job.applicationDeadline < new Date().toISOString().slice(0, 10) ? <p>Applications have closed.</p> : <ApplyForm jobId={job.id} />}
      <ReportForm type="Job" id={job.id} /></article></main>;
}

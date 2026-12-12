import Link from "next/link";
import { notFound } from "next/navigation";
import { EnquiryForm } from "../../../components/enquiry-form";
import { SaveButton } from "../../../components/save-button";
import { ReportForm } from "../../../components/report-form";
import type { Metadata } from "next";
import { siteOrigin } from "../../../lib/site";
import Image from "next/image";
type Company = { id: string; slug: string; name: string; city: string; description: string; companyType: string; foundedYear: number | null; employeeRange: string; services: string; website: string; publicEmail: string | null; publicPhone: string | null; acceptsEnquiries: boolean; isCompanyReviewed: boolean };
type Location = { id: string; city: string; state: string; country: string };
type Project = { id: string; title: string; category: string; location: string; coverMediaId: string | null };
type Job = { id: string; slug: string; title: string; city: string; employmentType: string; workArrangement: string };
export const dynamic = "force-dynamic";
export async function generateMetadata({ params }: { params: Promise<{ id: string }> }): Promise<Metadata> {
  const { id } = await params;
  if (!/^[a-zA-Z0-9-]{1,100}$/.test(id)) return { title: "Company" };
  try {
    const response = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/companies/" + id, { cache: "no-store" });
    if (!response.ok) return { title: "Company", robots: { index: false } };
    const company = await response.json() as Company;
    const description = company.description.slice(0, 160) || "Company in " + company.city;
    const origin = siteOrigin();
    return { title: company.name, description, openGraph: { title: company.name, description }, ...(origin ? { alternates: { canonical: origin + "/companies/" + company.slug } } : {}) };
  } catch { return { title: "Company", robots: { index: false } }; }
}
export default async function CompanyPage({ params, searchParams }: { params: Promise<{ id: string }>; searchParams: Promise<{ locationPage?: string }> }) {
  const { id } = await params;
  const requestedPage = Number((await searchParams).locationPage ?? "1");
  const locationPage = Number.isInteger(requestedPage) && requestedPage >= 1 && requestedPage <= 10000 ? requestedPage : 1;
  if (!/^[a-zA-Z0-9-]{1,100}$/.test(id)) notFound();
  const response = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/companies/" + id, { cache: "no-store" });
  if (response.status === 404) notFound();
  if (!response.ok) throw new Error("Unable to load company.");
  const company = await response.json() as Company;
  const projectsResponse = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/portfolio-projects/page?companyId=" + company.id, { cache: "no-store" });
  if (!projectsResponse.ok) throw new Error("Unable to load projects.");
  const projects = await projectsResponse.json() as { items: Project[]; total: number };
  const jobsResponse = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/jobs?companyId=" + company.id + "&openOnly=true", { cache: "no-store" });
  const jobs = jobsResponse.ok ? await jobsResponse.json() as { items: Job[]; total: number } : null;
  const locationsResponse = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/companies/" + company.id + "/locations/page?page=" + locationPage, { cache: "no-store" });
  if (!locationsResponse.ok) throw new Error("Unable to load office locations.");
  const locations = await locationsResponse.json() as { items: Location[]; total: number; page: number; pageSize: number };
  const specialisationsResponse = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/companies/" + company.id + "/specialisations", { cache: "no-store" });
  const specialisations = specialisationsResponse.ok ? await specialisationsResponse.json() as { id: string; name: string }[] : null;
  const imageResponse = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/brand-images/companies/" + company.id + "/metadata", { cache: "no-store" });
  const images = imageResponse.ok ? await imageResponse.json() as string[] : [];
  const site = siteOrigin();
  const organisation = site ? { "@context": "https://schema.org", "@type": "Organization", name: company.name,
    url: site + "/companies/" + encodeURIComponent(company.slug), ...(company.description ? { description: company.description } : {}),
    ...(company.website && /^https?:\/\//i.test(company.website) ? { sameAs: company.website } : {}),
    ...(company.foundedYear ? { foundingDate: String(company.foundedYear) } : {}),
    ...(images.includes("logo") ? { logo: site + "/api/v1/brand-images/companies/" + company.id + "/logo" } : {}) } : null;
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    {organisation && <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: JSON.stringify(organisation).replace(/</g, "\\u003c") }} />}
    <article className="account-panel">{images.includes("cover") && <Image src={"/api/v1/brand-images/companies/" + company.id + "/cover"} alt="" width={1000} height={400} unoptimized className="portfolio-image" />}
      {images.includes("logo") && <Image src={"/api/v1/brand-images/companies/" + company.id + "/logo"} alt={company.name + " logo"} width={320} height={320} unoptimized className="profile-photo" />}
      <p className="eyebrow">Company profile</p><h1>{company.name}</h1>
      <p>{company.city}{company.companyType ? " · " + company.companyType : ""}</p>
      {company.isCompanyReviewed && <p>Company details reviewed by BuildLink.</p>}
      {company.foundedYear && <p>Founded {company.foundedYear}</p>}{company.employeeRange && <p>Team size: {company.employeeRange}</p>}
      {company.website && <p><a href={company.website} rel="noopener noreferrer" target="_blank">Company website</a></p>}
      {company.publicEmail && <p>Business email: <a href={"mailto:" + encodeURIComponent(company.publicEmail)}>{company.publicEmail}</a></p>}
      {company.publicPhone && <p>Business phone: <a href={"tel:" + company.publicPhone}>{company.publicPhone}</a></p>}
      <SaveButton kind="companies" id={company.id} /><h2>About</h2><p className="profile-biography">{company.description || "No description provided."}</p>
      {company.services && <p>Services: {company.services}</p>}
      {specialisations && specialisations.length > 0 && <p>Specialisations: {specialisations.map(item => item.name).join(", ")}</p>}
      {specialisations === null && <p>Specialisations are temporarily unavailable.</p>}
      {locations.total > 0 && <section><h2>Office locations</h2>{locations.items.map(location => <p key={location.id}>{location.city}, {location.state}, {location.country}</p>)}<nav aria-label="Office location pages">
        {locations.page > 1 && <Link href={`?locationPage=${locations.page - 1}`}>Previous</Link>}{locations.page * locations.pageSize < locations.total && <Link href={`?locationPage=${locations.page + 1}`}>Next</Link>}</nav></section>}
      <h2>Portfolio</h2>{projects.items.length === 0 ? <p>No published projects yet.</p> :
        projects.items.map(project => <article className="discovery-result" key={project.id}>{project.coverMediaId && <Image src={"/api/v1/portfolio-media/" + project.coverMediaId} alt="" width={640} height={400} unoptimized className="portfolio-image" />}<h3><Link href={"/portfolio/" + project.id}>{project.title}</Link></h3><p>{project.category} · {project.location}</p></article>)}
      {projects.total > projects.items.length && <p><Link href={"/portfolio?companyId=" + company.id}>Browse all portfolio projects</Link></p>}
      <section aria-label="Company jobs"><h2>Open jobs</h2>{jobs === null ? <p>Jobs are temporarily unavailable.</p> : jobs.items.length === 0 ? <p>No open jobs at this company.</p> : <>
        {jobs.items.map(job => <article key={job.id} className="discovery-result"><h3><Link href={"/jobs/" + job.slug}>{job.title}</Link></h3><p>{job.city} · {job.employmentType} · {job.workArrangement}</p></article>)}
        {jobs.total > jobs.items.length && <p><Link href={"/jobs?companyId=" + company.id + "&openOnly=true"}>View all open jobs</Link></p>}
      </>}</section>
      {company.acceptsEnquiries ? <EnquiryForm recipientId={company.id} type="company" /> : <p>This company is not accepting new enquiries.</p>}<ReportForm type="Company" id={company.id} /></article></main>;
}

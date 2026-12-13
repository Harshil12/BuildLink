import Link from "next/link";
import { notFound } from "next/navigation";
import { EnquiryForm } from "../../../components/enquiry-form";
import { SaveButton } from "../../../components/save-button";
import { ReportForm } from "../../../components/report-form";
import type { Metadata } from "next";
import { siteOrigin } from "../../../lib/site";
import Image from "next/image";
import type { PublicProfessionalProfile } from "../../../lib/api-contracts";

type Project = { id: string; title: string; category: string; location: string; coverMediaId: string | null };
type Entry = { id: string; kind: string; title: string; organisation: string; description: string; startYear: number | null; endYear: number | null };

export const dynamic = "force-dynamic";

export async function generateMetadata({ params }: { params: Promise<{ id: string }> }): Promise<Metadata> {
  const { id } = await params;
  if (!/^[a-zA-Z0-9-]{1,100}$/.test(id)) return { title: "Professional" };
  try {
    const response = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/professionals/" + id, { cache: "no-store" });
    if (!response.ok) return { title: "Professional", robots: { index: false } };
    const profile = await response.json() as PublicProfessionalProfile;
    const title = profile.fullName + " — " + profile.headline;
    const description = profile.biography.slice(0, 160) || profile.headline + " in " + profile.city;
    const origin = siteOrigin();
    return { title, description, openGraph: { title, description }, ...(origin ? { alternates: { canonical: origin + "/professionals/" + profile.slug } } : {}) };
  } catch { return { title: "Professional", robots: { index: false } }; }
}

export default async function PublicProfilePage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!/^[a-zA-Z0-9-]{1,100}$/.test(id)) notFound();
  const origin = process.env.API_ORIGIN ?? "http://localhost:8080";
  const response = await fetch(origin + "/api/v1/professionals/" + id, { cache: "no-store" });
  if (response.status === 404) notFound();
  if (!response.ok) throw new Error("Unable to load profile.");
  const profile = await response.json() as PublicProfessionalProfile;
  const projectResponse = await fetch(origin + "/api/v1/portfolio-projects/page?professionalProfileId=" + profile.id, { cache: "no-store" });
  if (!projectResponse.ok) throw new Error("Unable to load projects.");
  const projects = await projectResponse.json() as { items: Project[]; total: number };
  const entriesResponse = await fetch(origin + "/api/v1/professionals/" + profile.id + "/entries/page", { cache: "no-store" });
  if (!entriesResponse.ok) throw new Error("Unable to load profile details.");
  const entries = await entriesResponse.json() as { items: Entry[]; total: number };
  const taxonomyResponse = await fetch(origin + "/api/v1/professionals/" + profile.id + "/taxonomy", { cache: "no-store" });
  if (!taxonomyResponse.ok) throw new Error("Unable to load specialisations.");
  const taxonomy = await taxonomyResponse.json() as { primaryCategory: string; specialisations: string[]; skills: string[]; additionalCategories: string[] };
  const imageResponse = await fetch(origin + "/api/v1/brand-images/professionals/" + profile.id + "/metadata", { cache: "no-store" });
  const images = imageResponse.ok ? await imageResponse.json() as string[] : [];
  return <main className="account-page public-detail-page">
    <Link className="wordmark" href="/">Build<span>Link</span></Link>
    <article className="account-panel">
      {images.includes("cover") && <Image src={"/api/v1/brand-images/professionals/" + profile.id + "/cover"} alt="" width={1000} height={400} unoptimized className="portfolio-image" />}
      {images.includes("photo") && <Image src={"/api/v1/brand-images/professionals/" + profile.id + "/photo"} alt={profile.fullName} width={320} height={320} unoptimized className="profile-photo" />}
      <p className="eyebrow">Professional profile</p><h1>{profile.fullName}</h1>
      <p>{profile.headline} · {profile.city}</p>
      <p>Profession: {taxonomy.primaryCategory}</p>
      {profile.isProfessionallyReviewed && <p>Professional credentials reviewed by BuildLink.</p>}
      {profile.website && <p><a href={profile.website} target="_blank" rel="noopener noreferrer">Professional website</a></p>}
      <p>{[profile.state, profile.country].filter(Boolean).join(", ")}{profile.yearsExperience !== null ? " · " + profile.yearsExperience + " years of experience" : ""}</p>
      {(profile.employmentAvailable || profile.freelanceAvailable || profile.projectAvailable) && <p>Available for: {[profile.employmentAvailable && "employment", profile.freelanceAvailable && "freelance", profile.projectAvailable && "projects"].filter(Boolean).join(", ")}</p>}
      <SaveButton kind="professionals" id={profile.id} />
      <h2>About</h2><p className="profile-biography">{profile.biography || "No biography provided."}</p>
      {taxonomy.additionalCategories.length > 0 && <p>Additional professions: {taxonomy.additionalCategories.join(", ")}</p>}
      {taxonomy.specialisations.length > 0 && <p>Specialisations: {taxonomy.specialisations.join(", ")}</p>}
      {taxonomy.skills.length > 0 && <p>Skills: {taxonomy.skills.join(", ")}</p>}
      {entries.items.length > 0 && <section><h2>Experience and qualifications</h2>{entries.items.map(entry =>
        <article className="discovery-result" key={entry.id}><p className="eyebrow">{entry.kind}</p><h3>{entry.title}</h3>
          <p>{entry.organisation}{entry.startYear ? " · " + entry.startYear : ""}{entry.endYear ? "–" + entry.endYear : ""}</p>
          {entry.description && <p className="profile-biography">{entry.description}</p>}</article>)}
        {entries.total > entries.items.length && <p><Link href={`/professionals/${profile.id}/entries`}>Browse all profile details</Link></p>}</section>}
      <h2>Portfolio</h2>{projects.items.length === 0 ? <p>No published projects yet.</p> :
        projects.items.map(project => <article className="discovery-result" key={project.id}>{project.coverMediaId && <Image src={"/api/v1/portfolio-media/" + project.coverMediaId} alt="" width={640} height={400} unoptimized className="portfolio-image" />}<h3><Link href={"/portfolio/" + project.id}>{project.title}</Link></h3><p>{project.category} · {project.location}</p></article>)}
      {projects.total > projects.items.length && <p><Link href={"/portfolio?professionalProfileId=" + profile.id}>Browse all portfolio projects</Link></p>}
      {profile.acceptsEnquiries ? <><p>{profile.preferredEnquiryContact === "Phone" ? "This professional prefers to respond by phone." : profile.preferredEnquiryContact === "Email" ? "This professional prefers to respond by email." : "This professional has no preferred response method."} You can choose your own preferred contact method below.</p><EnquiryForm recipientId={profile.id} type="professional" /></> : <p>This professional is not accepting new enquiries.</p>}
      <ReportForm type="Professional" id={profile.id} />
    </article>
  </main>;
}

import Link from "next/link";
import { notFound } from "next/navigation";
import Image from "next/image";
import { ReportForm } from "../../../components/report-form";
type Project = { title: string; category: string; location: string; description: string; completionYear: number | null; projectStatus: string | null; services: string | null; collaborators: string | null; areaSquareMetres: number | null };
type Media = { id: string; caption: string };
type Collaborator = { name: string; role: string };
export const dynamic = "force-dynamic";
export default async function PortfolioPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(id)) notFound();
  const response = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/portfolio-projects/" + id, { cache: "no-store" });
  if (response.status === 404) notFound();
  if (!response.ok) throw new Error("Unable to load project.");
  const project = await response.json() as Project;
  const mediaResponse = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/portfolio-projects/" + id + "/media", { cache: "no-store" });
  if (!mediaResponse.ok) throw new Error("Unable to load project images.");
  const media = await mediaResponse.json() as Media[];
  const collaboratorsResponse = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/portfolio-projects/" + id + "/collaborators", { cache: "no-store" });
  if (!collaboratorsResponse.ok) throw new Error("Unable to load project collaborators.");
  const collaborators = await collaboratorsResponse.json() as Collaborator[];
  return <main className="account-page public-detail-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <article className="account-panel"><p className="eyebrow">Portfolio project</p><h1>{project.title}</h1>
      <p>{project.category} · {project.location}{project.completionYear ? " · " + project.completionYear : ""}</p>
      {project.projectStatus && <p>Status: {project.projectStatus}</p>}
      {project.areaSquareMetres !== null && <p>Area: {project.areaSquareMetres.toLocaleString("en-IN")} m²</p>}
      <h2>About</h2><p className="profile-biography">{project.description}</p>
      {project.services && <><h2>Services provided</h2><p className="profile-biography">{project.services}</p></>}
      {project.collaborators && <><h2>Collaborators</h2><p className="profile-biography">{project.collaborators}</p></>}
      {collaborators.length > 0 && <section><h2>Project team</h2><ul>{collaborators.map((item, index) => <li key={item.name + item.role + index}>{item.name} · {item.role}</li>)}</ul></section>}
      {media.map(item => <figure key={item.id}><Image src={"/api/v1/portfolio-media/" + item.id} alt={item.caption || "Portfolio image"} width={800} height={600} unoptimized className="portfolio-image" /><figcaption>{item.caption}</figcaption></figure>)}
      <ReportForm type="Portfolio" id={id} />
    </article></main>;
}

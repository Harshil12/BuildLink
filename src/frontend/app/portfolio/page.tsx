import Link from "next/link";
import Image from "next/image";
import { notFound } from "next/navigation";
import type { PagedResult, PublicPortfolioProject } from "../../lib/api-contracts";

type Result = PagedResult<PublicPortfolioProject>;
export const dynamic = "force-dynamic";
export const metadata = { title: "Portfolio projects", robots: { index: false } };

export default async function PortfolioList({ searchParams }: { searchParams: Promise<{ companyId?: string; professionalProfileId?: string; page?: string }> }) {
  const params = await searchParams;
  const company = typeof params.companyId === "string" ? params.companyId : undefined;
  const professional = typeof params.professionalProfileId === "string" ? params.professionalProfileId : undefined;
  const id = company ?? professional;
  const page = params.page === undefined ? 1 : Number(params.page);
  if (!id || !!company === !!professional || !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(id) || !Number.isInteger(page) || page < 1 || page > 10000) notFound();
  const filter = company ? "companyId" : "professionalProfileId";
  const query = new URLSearchParams({ [filter]: id, page: String(page) });
  const response = await fetch((process.env.API_ORIGIN ?? "http://localhost:8080") + "/api/v1/portfolio-projects/page?" + query, { cache: "no-store" });
  if (!response.ok) throw new Error("Unable to load portfolio projects.");
  const result = await response.json() as Result;
  function pageHref(number: number) { return `/portfolio?${new URLSearchParams({ [filter]: id!, page: String(number) })}`; }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link><section className="account-panel">
    <h1>Portfolio projects</h1><p>{result.total} published projects</p>
    {result.items.length === 0 && <p>No projects on this page.</p>}
    {result.items.map(project => <article className="discovery-result" key={project.id}>
      {project.coverMediaId && <Image src={"/api/v1/portfolio-media/" + project.coverMediaId} alt="" width={640} height={400} unoptimized className="portfolio-image" />}
      <h2><Link href={"/portfolio/" + project.id}>{project.title}</Link></h2><p>{project.category} · {project.location}</p>
    </article>)}
    <nav aria-label="Portfolio result pages">{page > 1 && <Link href={pageHref(page - 1)}>Previous</Link>} <span>Page {page}</span> {page * result.pageSize < result.total && <Link href={pageHref(page + 1)}>Next</Link>}</nav>
  </section></main>;
}

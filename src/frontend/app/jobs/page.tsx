import Link from "next/link";
import { TaxonomyFilter } from "../../components/taxonomy-picker";
import { DiscoveryFilters } from "../../components/discovery-filters";
import { ArrowUpRight, BriefcaseBusiness, MapPin } from "lucide-react";
import type { PublicJob, PagedResult } from "../../lib/api-contracts";
type Category = { id: string; name: string };
type Filters = { q?: string; city?: string; companyId?: string; categoryId?: string; skillId?: string; employmentType?: string; workArrangement?: string; experience?: string; openOnly?: string; sort?: string; page?: string };
export const dynamic = "force-dynamic";
export const metadata = { title: "Jobs and internships" };
export default async function JobsPage({ searchParams }: { searchParams: Promise<Filters> }) {
  const filters = await searchParams;
  const query = new URLSearchParams();
  for (const key of ["q", "city", "companyId", "categoryId", "skillId", "employmentType", "workArrangement", "experience", "openOnly", "sort", "page"] as const) if (typeof filters[key] === "string" && filters[key]) query.set(key, filters[key]!);
  let results: PagedResult<PublicJob> | null = null;
  let categories: Category[] = [];
  try {
    const origin = process.env.API_ORIGIN ?? "http://localhost:8080";
    const [response, categoryResponse] = await Promise.all([
      fetch(origin + "/api/v1/jobs?" + query.toString(), { cache: "no-store" }),
      fetch(origin + "/api/v1/professional-categories", { cache: "no-store" }),
    ]);
    if (response.ok) results = await response.json() as PagedResult<PublicJob>;
    if (categoryResponse.ok) categories = await categoryResponse.json() as Category[];
  } catch { /* Render an error state when the service cannot be reached. */ }
  function pageLink(page: number) { const params = new URLSearchParams(query); params.set("page", String(page)); return "/jobs?" + params.toString(); }
  return <main className="shell discovery-page">
    <header className="discovery-header"><Link className="wordmark" href="/">Build<span>Link</span></Link><Link href="/">Home</Link></header>
    <p className="eyebrow">Career opportunities</p><h1>Jobs and internships</h1>
    {filters.companyId && <p>Showing jobs for a selected company. <Link href="/jobs">View jobs from all companies</Link></p>}
    <DiscoveryFilters hasFilters={[...query.keys()].some(key => key !== "page")}><form className="discovery-form" action="/jobs">
      {filters.companyId && <input type="hidden" name="companyId" value={filters.companyId} />}
      <label>Job title<input name="q" maxLength={100} defaultValue={filters.q} /></label>
      <label>City<input name="city" maxLength={100} defaultValue={filters.city} /></label>
      <label>Profession<select name="categoryId" defaultValue={filters.categoryId ?? ""}><option value="">All professions</option>
        {categories.map(category => <option key={category.id} value={category.id}>{category.name}</option>)}</select></label>
      <TaxonomyFilter kind="skills" label="Skill" name="skillId" value={filters.skillId} />
      <label>Employment type<select name="employmentType" defaultValue={filters.employmentType ?? ""}><option value="">All types</option>
        {["Full-time", "Part-time", "Internship", "Contract", "Freelance"].map(type => <option key={type}>{type}</option>)}</select></label>
      <label>Work arrangement<select name="workArrangement" defaultValue={filters.workArrangement ?? ""}><option value="">All arrangements</option>
        {["On-site", "Hybrid", "Remote"].map(type => <option key={type}>{type}</option>)}</select></label>
      <label>Your years of experience<input name="experience" type="number" min={0} max={80} defaultValue={filters.experience} /></label>
      <label>Application status<select name="openOnly" defaultValue={filters.openOnly ?? ""}><option value="">All published jobs</option><option value="true">Applications open</option></select></label>
      <label>Sort by<select name="sort" defaultValue={filters.sort ?? "newest"}><option value="newest">Newest</option><option value="deadline">Nearest deadline</option></select></label>
      <button className="button button-primary">Search</button>
    </form></DiscoveryFilters>
    {!results ? <p role="alert">Unable to load jobs. Please try again later.</p> :
      <section aria-label="Job results"><p>{results.total} {results.total === 1 ? "job" : "jobs"} found</p>
        {results.items.length === 0 ? <div className="empty-state"><p>No published jobs match these filters.</p><Link className="text-link" href="/jobs">Clear filters</Link></div> :
          <div className="discovery-results">{results.items.map(job => <article className="discovery-result" key={job.id}>
            <p className="result-kicker">{job.companyName}</p><h2><Link href={"/jobs/" + job.slug}>{job.title}</Link></h2><div className="result-meta"><span><MapPin size={15} aria-hidden="true" />{job.city}</span><span><BriefcaseBusiness size={15} aria-hidden="true" />{job.employmentType}</span><span>{job.workArrangement}</span></div><Link className="result-link" href={"/jobs/" + job.slug}>View opportunity <ArrowUpRight size={16} aria-hidden="true" /></Link></article>)}</div>}
        <nav className="pagination" aria-label="Results pages">
          {results.page > 1 && <Link href={pageLink(results.page - 1)}>Previous</Link>}
          {results.page * results.pageSize < results.total && <Link href={pageLink(results.page + 1)}>Next</Link>}
        </nav>
      </section>}
  </main>;
}

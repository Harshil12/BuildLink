import Link from "next/link";
import { TaxonomyFilter } from "../../components/taxonomy-picker";
import { DiscoveryFilters } from "../../components/discovery-filters";
import { ArrowUpRight, BadgeCheck, MapPin } from "lucide-react";

type Company = { id: string; slug: string; name: string; city: string; description: string; isCompanyReviewed: boolean };
type Results = { items: Company[]; page: number; pageSize: number; total: number };
type Filters = { q?: string; city?: string; state?: string; service?: string; specialisationId?: string; reviewed?: string; page?: string };
export const dynamic = "force-dynamic";
export const metadata = { title: "Companies and studios" };

export default async function CompaniesPage({ searchParams }: { searchParams: Promise<Filters> }) {
  const filters = await searchParams;
  const query = new URLSearchParams();
  for (const key of ["q", "city", "state", "service", "specialisationId", "reviewed", "page"] as const) {
    if (typeof filters[key] === "string" && filters[key]) query.set(key, filters[key]!);
  }
  let results: Results | null = null;
  try {
    const origin = process.env.API_ORIGIN ?? "http://localhost:8080";
    const response = await fetch(origin + "/api/v1/companies?" + query.toString(), { cache: "no-store" });
    if (response.ok) results = await response.json() as Results;
  } catch { /* The error state below is shown when the service is unavailable. */ }
  function pageLink(page: number) {
    const params = new URLSearchParams(query);
    params.set("page", String(page));
    return "/companies?" + params.toString();
  }
  return <main className="shell discovery-page">
    <header className="discovery-header"><Link className="wordmark" href="/">Build<span>Link</span></Link><Link href="/">Home</Link></header>
    <p className="eyebrow">BuildLink network</p><h1>Companies and studios</h1>
    <p className="lede">Discover practices working across the built environment.</p>
    <DiscoveryFilters hasFilters={[...query.keys()].some(key => key !== "page")}><form className="discovery-form" action="/companies">
      <label>Company name<input name="q" maxLength={100} defaultValue={filters.q} /></label>
      <label>City<input name="city" maxLength={100} defaultValue={filters.city} /></label>
      <label>Office state<input name="state" maxLength={100} defaultValue={filters.state} /></label>
      <label>Service<input name="service" maxLength={100} defaultValue={filters.service} /></label>
      <TaxonomyFilter kind="specialisations" label="Specialisation" name="specialisationId" value={filters.specialisationId} />
      <label>Review status<select name="reviewed" defaultValue={filters.reviewed ?? ""}><option value="">Any review status</option><option value="true">Reviewed by BuildLink</option></select></label>
      <button className="button button-primary">Search</button>
    </form></DiscoveryFilters>
    {!results ? <p role="alert">Unable to load companies. Please try again later.</p> :
      <section aria-label="Search results"><p>{results.total} {results.total === 1 ? "company" : "companies"} found</p>
        {results.items.length === 0 ? <div className="empty-state"><p>No published companies match these filters.</p><Link className="text-link" href="/companies">Clear filters</Link></div> :
          <div className="discovery-results">{results.items.map(company => <article className="discovery-result" key={company.id}>
            <div className="result-card-heading"><span className="result-avatar" aria-hidden="true">{company.name.trim().charAt(0).toUpperCase()}</span><h2><Link href={"/companies/" + company.slug}>{company.name}</Link></h2></div>
            <div className="result-meta"><span><MapPin size={15} aria-hidden="true" />{company.city}</span></div>
            {company.isCompanyReviewed && <p className="result-reviewed"><BadgeCheck size={15} aria-hidden="true" /> Company details reviewed by BuildLink</p>}
            <Link className="result-link" href={"/companies/" + company.slug}>View company <ArrowUpRight size={16} aria-hidden="true" /></Link></article>)}</div>}
        <nav className="pagination" aria-label="Results pages">
          {results.page > 1 && <Link href={pageLink(results.page - 1)}>Previous</Link>}
          {results.page * results.pageSize < results.total && <Link href={pageLink(results.page + 1)}>Next</Link>}
        </nav>
      </section>}
  </main>;
}

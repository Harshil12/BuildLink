import Link from "next/link";
import { TaxonomyFilter } from "../../components/taxonomy-picker";
import { DiscoveryFilters } from "../../components/discovery-filters";
import { ArrowUpRight, BadgeCheck, MapPin } from "lucide-react";

type Category = { id: string; name: string };
type Profile = { id: string; slug: string; fullName: string; headline: string; city: string; yearsExperience: number | null; isProfessionallyReviewed: boolean };
type Results = { items: Profile[]; page: number; pageSize: number; total: number };
type Params = { q?: string; city?: string; state?: string; reviewed?: string; sort?: string; categoryId?: string; specialisationId?: string; skillId?: string; minExperience?: string; maxExperience?: string; availability?: string; page?: string };

export const dynamic = "force-dynamic";
export const metadata = { title: "Find professionals" };

export default async function ProfessionalsPage({ searchParams }: { searchParams: Promise<Params> }) {
  const filters = await searchParams;
  const origin = process.env.API_ORIGIN ?? "http://localhost:8080";
  const query = new URLSearchParams();
  for (const key of ["q", "city", "state", "reviewed", "sort", "categoryId", "specialisationId", "skillId", "minExperience", "maxExperience", "availability", "page"] as const) {
    if (typeof filters[key] === "string" && filters[key]) query.set(key, filters[key]!);
  }
  let categories: Category[] = [];
  let results: Results | null = null;
  let error = false;
  try {
    const [categoryResponse, resultsResponse] = await Promise.all([
      fetch(origin + "/api/v1/professional-categories", { cache: "no-store" }),
      fetch(origin + "/api/v1/professionals?" + query.toString(), { cache: "no-store" }),
    ]);
    if (!categoryResponse.ok || !resultsResponse.ok) throw new Error();
    categories = await categoryResponse.json() as Category[];
    results = await resultsResponse.json() as Results;
  } catch { error = true; }

  function pageLink(page: number) {
    const params = new URLSearchParams(query);
    params.set("page", String(page));
    return "/professionals?" + params.toString();
  }

  return <main className="shell discovery-page">
    <header className="discovery-header"><Link className="wordmark" href="/">Build<span>Link</span></Link><Link href="/">Home</Link></header>
    <p className="eyebrow">BuildLink network</p><h1>Find professionals</h1>
    <p className="lede">Discover people working across the built environment.</p>
    <DiscoveryFilters hasFilters={[...query.keys()].some(key => key !== "page")}><form className="discovery-form" action="/professionals">
      <label>Keyword<input name="q" maxLength={100} defaultValue={filters.q} placeholder="Name or headline" /></label>
      <label>City<input name="city" maxLength={100} defaultValue={filters.city} placeholder="Mumbai" /></label>
      <label>State<input name="state" maxLength={100} defaultValue={filters.state} placeholder="Maharashtra" /></label>
      <label>Profession<select name="categoryId" defaultValue={filters.categoryId ?? ""}>
        <option value="">All professions</option>
        {categories.map(category => <option key={category.id} value={category.id}>{category.name}</option>)}
      </select></label>
      <TaxonomyFilter kind="specialisations" label="Specialisation" name="specialisationId" value={filters.specialisationId} />
      <TaxonomyFilter kind="skills" label="Skill" name="skillId" value={filters.skillId} />
      <label>Minimum experience<input name="minExperience" type="number" min={0} max={80} defaultValue={filters.minExperience} /></label>
      <label>Maximum experience<input name="maxExperience" type="number" min={0} max={80} defaultValue={filters.maxExperience} /></label>
      <label>Availability<select name="availability" defaultValue={filters.availability ?? ""}><option value="">Any availability</option>
        <option value="employment">Employment</option><option value="freelance">Freelance</option><option value="project">Projects</option></select></label>
      <label>Credential review<select name="reviewed" defaultValue={filters.reviewed ?? ""}><option value="">Any review status</option><option value="true">Reviewed by BuildLink</option></select></label>
      <label>Sort by<select name="sort" defaultValue={filters.sort ?? "name"}><option value="name">Name</option><option value="experience">Experience</option></select></label>
      <button className="button button-primary">Search</button>
    </form></DiscoveryFilters>
    {error ? <p role="alert">Unable to load professionals. Please try again later.</p> :
      results && <section aria-label="Search results">
        <p>{results.total} {results.total === 1 ? "professional" : "professionals"} found</p>
        {results.items.length === 0 ? <div className="empty-state"><p>No published profiles match these filters.</p><Link className="text-link" href="/professionals">Clear filters</Link></div> :
          <div className="discovery-results">{results.items.map(profile =>
            <article className="discovery-result" key={profile.id}>
              <div className="result-card-heading"><span className="result-avatar" aria-hidden="true">{profile.fullName.trim().charAt(0).toUpperCase()}</span><div><h2><Link href={"/professionals/" + profile.slug}>{profile.fullName}</Link></h2><p className="result-subtitle">{profile.headline}</p></div></div>
              <div className="result-meta"><span><MapPin size={15} aria-hidden="true" />{profile.city}</span>{profile.yearsExperience !== null && <span>{profile.yearsExperience} years of experience</span>}</div>
              {profile.isProfessionallyReviewed && <p className="result-reviewed"><BadgeCheck size={15} aria-hidden="true" /> Credentials reviewed by BuildLink</p>}
              <Link className="result-link" href={"/professionals/" + profile.slug}>View profile <ArrowUpRight size={16} aria-hidden="true" /></Link>
            </article>)}</div>}
        <nav className="pagination" aria-label="Results pages">
          {results.page > 1 && <Link href={pageLink(results.page - 1)}>Previous</Link>}
          {results.page * results.pageSize < results.total && <Link href={pageLink(results.page + 1)}>Next</Link>}
        </nav>
      </section>}
  </main>;
}

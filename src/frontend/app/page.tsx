import Link from "next/link";
import {
  ArrowUpRight,
  BriefcaseBusiness,
  Building2,
  Compass,
  MapPin,
  UsersRound,
} from "lucide-react";
import { HomeSearch } from "../components/home-search";
import Image from "next/image";

type Category = { id: string; name: string };
type Professional = { id: string; slug: string; fullName: string; headline: string; city: string; yearsExperience: number | null; isProfessionallyReviewed: boolean };
type Company = { id: string; slug: string; name: string; city: string; services: string; isCompanyReviewed: boolean };
type Job = { id: string; slug: string; title: string; city: string; companyName: string; employmentType: string; minExperience: number | null; maxExperience: number | null };
type Page<T> = { items: T[] };

export const dynamic = "force-dynamic";

export default async function HomePage() {
  let categories: Category[] = [];
  let professionals: Professional[] | null = null;
  let companies: Company[] | null = null;
  let jobs: Job[] | null = null;
  const professionalImages: Record<string, boolean> = {};
  const companyImages: Record<string, boolean> = {};
  try {
    const origin = process.env.API_ORIGIN ?? "http://localhost:8080";
    const [categoryResponse, professionalResponse, companyResponse, jobResponse] = await Promise.all([
      fetch(origin + "/api/v1/professional-categories", { cache: "no-store" }),
      fetch(origin + "/api/v1/professionals", { cache: "no-store" }),
      fetch(origin + "/api/v1/companies", { cache: "no-store" }),
      fetch(origin + "/api/v1/jobs?openOnly=true", { cache: "no-store" }),
    ]);
    if (categoryResponse.ok) categories = await categoryResponse.json() as Category[];
    if (professionalResponse.ok) professionals = (await professionalResponse.json() as Page<Professional>).items.slice(0, 3);
    if (companyResponse.ok) companies = (await companyResponse.json() as Page<Company>).items.slice(0, 3);
    if (jobResponse.ok) jobs = (await jobResponse.json() as Page<Job>).items.slice(0, 3);
    await Promise.all([
      ...(professionals ?? []).map(async profile => {
        const response = await fetch(origin + "/api/v1/brand-images/professionals/" + profile.id + "/metadata", { cache: "no-store" });
        if (response.ok) professionalImages[profile.id] = (await response.json() as string[]).includes("photo");
      }),
      ...(companies ?? []).map(async company => {
        const response = await fetch(origin + "/api/v1/brand-images/companies/" + company.id + "/metadata", { cache: "no-store" });
        if (response.ok) companyImages[company.id] = (await response.json() as string[]).includes("logo");
      }),
    ]);
  } catch { /* The category section displays a service-unavailable message below. */ }
  return (
    <main>
      <a className="skip-link" href="#main-content">Skip to content</a>
      <header className="site-header shell">
        <Link className="wordmark" href="/" aria-label="BuildLink home">Build<span>Link</span></Link>
        <nav aria-label="Primary navigation">
          <Link href="/professionals">Find professionals</Link>
          <Link href="/companies">Companies</Link>
          <Link href="/jobs">Jobs</Link>
          <Link href="/about">About</Link>
          <a href="#categories-heading">Disciplines</a>
          <a href="#how-it-works">How it works</a>
        </nav>
        <div className="header-actions">
          <Link href="/account">Account</Link>
          <Link className="button button-primary" href="/register">Join BuildLink <ArrowUpRight size={15} aria-hidden="true" /></Link>
        </div>
        <details className="mobile-navigation">
          <summary aria-label="Open navigation menu"><span aria-hidden="true">☰</span> Menu</summary>
          <div><Link href="/professionals">Find professionals</Link><Link href="/companies">Companies</Link>
            <Link href="/jobs">Jobs</Link><Link href="/about">About</Link><a href="#how-it-works">How it works</a><Link href="/account">Account</Link><Link href="/register">Join BuildLink</Link></div>
        </details>
      </header>

      <section className="hero shell" id="main-content">
        <div className="hero-copy">
          <p className="eyebrow hero-eyebrow"><span aria-hidden="true" /> The AEC professional network</p>
          <h1>Good work starts with <em>the right people.</em></h1>
          <p className="lede">Discover the people and studios shaping the built environment. Find collaborators, career opportunities and the right expertise for your next project.</p>
          <div className="hero-actions">
            <Link className="button button-primary" href="/professionals">Find a professional <ArrowUpRight size={17} /></Link>
            <Link className="button button-quiet" href="/jobs">Explore opportunities <ArrowUpRight size={17} aria-hidden="true" /></Link>
          </div>
          <div className="hero-meta"><span>Architecture</span><span>Engineering</span><span>Construction</span></div>
        </div>
        <div className="hero-visual" aria-hidden="true"><div className="hero-visual-caption"><span>Built for the people</span><strong>behind the places.</strong></div><span className="hero-visual-index">BL / 01</span></div>
      </section>

      <section className="search-section shell" aria-label="Search BuildLink"><div className="search-intro"><p className="eyebrow">Find your next connection</p><h2>Where would you like to start?</h2><p><MapPin size={16} aria-hidden="true" /> Starting in Mumbai, Maharashtra</p></div><HomeSearch /></section>

      <section className="section shell">
        <div className="section-heading"><div><p className="eyebrow">Discover talent</p><h2>Professionals in the network.</h2></div><Link className="arrow-link" href="/professionals">View all professionals</Link></div>
        {professionals === null ? <p className="empty-state">Professional profiles are temporarily unavailable. Please try again later.</p> : professionals.length === 0 ? <div className="empty-state"><p>No published profiles yet.</p><Link className="text-link" href="/register">Create your profile <ArrowUpRight size={15} aria-hidden="true" /></Link></div> :
          <div className="professional-grid">{professionals.map(profile => <article className="person-card" key={profile.id}><div className="person-content">
            {professionalImages[profile.id] && <Image src={"/api/v1/brand-images/professionals/" + profile.id + "/photo"} alt={profile.fullName} width={320} height={320} unoptimized className="profile-photo" />}
            <p className="role">{profile.headline} · {profile.city}</p><h3><Link href={"/professionals/" + profile.slug}>{profile.fullName}</Link></h3>
            {profile.yearsExperience !== null && <p>{profile.yearsExperience} years of experience</p>}
            {profile.isProfessionallyReviewed && <p>Credentials reviewed by BuildLink</p>}</div></article>)}</div>}
      </section>

      <section className="feature-band"><div className="section shell">
        <div className="section-heading"><div><p className="eyebrow">Studios and companies</p><h2>Find a practice for your project.</h2></div><Link className="arrow-link" href="/companies">View all companies</Link></div>
        {companies === null ? <p className="empty-state">Companies are temporarily unavailable. Please try again later.</p> : companies.length === 0 ? <div className="empty-state"><p>No published companies yet.</p><Link className="text-link" href="/register">Join as a company <ArrowUpRight size={15} aria-hidden="true" /></Link></div> :
          <div className="professional-grid">{companies.map(company => <article className="person-card" key={company.id}><div className="person-content">
            {companyImages[company.id] && <Image src={"/api/v1/brand-images/companies/" + company.id + "/logo"} alt={company.name + " logo"} width={320} height={320} unoptimized className="profile-photo" />}
            <p className="role">{company.city}</p><h3><Link href={"/companies/" + company.slug}>{company.name}</Link></h3>
            {company.services && <p>{company.services}</p>}{company.isCompanyReviewed && <p>Company details reviewed by BuildLink</p>}</div></article>)}</div>}
      </div></section>

      <section className="section shell">
        <div className="section-heading"><div><p className="eyebrow">Career opportunities</p><h2>Latest jobs and internships.</h2></div><Link className="arrow-link" href="/jobs">View all jobs</Link></div>
        {jobs === null ? <p className="empty-state">Jobs are temporarily unavailable. Please try again later.</p> : jobs.length === 0 ? <div className="empty-state"><p>No published jobs yet.</p><Link className="text-link" href="/jobs">Explore opportunities <ArrowUpRight size={15} aria-hidden="true" /></Link></div> :
          <div className="job-list">{jobs.map(job => <Link href={"/jobs/" + job.slug} className="job-row" key={job.id}><div>
            <p className="role">{job.companyName}</p><h3>{job.title}</h3><p>{job.city} · {job.employmentType}</p>
            {(job.minExperience !== null || job.maxExperience !== null) && <p>Experience: {job.minExperience ?? 0}–{job.maxExperience ?? "more"} years</p>}</div><ArrowUpRight size={18} /></Link>)}</div>}
      </section>

      <section className="section shell" aria-labelledby="categories-heading">
        <div className="section-heading">
          <div><p className="eyebrow">Built for the industry</p><h2 id="categories-heading">Every discipline, one connected practice.</h2></div>
        </div>
        {categories.length === 0 ? <p>Professional categories are not available right now.</p> : <div className="category-grid">
          {categories.map(category => (
            <Link className="category-card" key={category.id} href={"/professionals?categoryId=" + category.id}>
              <Compass aria-hidden="true" size={25} strokeWidth={1.5} />
              <h3>{category.name}</h3><p>Explore published profiles</p><ArrowUpRight className="card-arrow" size={17} />
            </Link>
          ))}
        </div>}
      </section>

      <section className="feature-band" id="how-it-works">
        <div className="shell section">
          <div className="section-heading">
            <div><p className="eyebrow">How it works</p><h2>Better connections for the work ahead.</h2></div>
          </div>
          <div className="professional-grid audience-grid">
            <article className="audience-card"><span className="audience-icon"><UsersRound size={22} aria-hidden="true" /></span><h3>For clients</h3><p>Discover professionals and studios for your project.</p><Link href="/professionals">Find professionals <ArrowUpRight size={16} aria-hidden="true" /></Link></article>
            <article className="audience-card"><span className="audience-icon"><BriefcaseBusiness size={22} aria-hidden="true" /></span><h3>For professionals</h3><p>Showcase your work and find opportunities in your discipline.</p><Link href="/jobs">Explore jobs <ArrowUpRight size={16} aria-hidden="true" /></Link></article>
            <article className="audience-card"><span className="audience-icon"><Building2 size={22} aria-hidden="true" /></span><h3>For companies</h3><p>Present your practice and connect with industry talent.</p><Link href="/register">Join BuildLink <ArrowUpRight size={16} aria-hidden="true" /></Link></article>
          </div>
        </div>
      </section>

      <section className="join-band shell">
        <p className="eyebrow">Build your presence</p><h2>Your work belongs in the conversation.</h2>
        <p>Join a professional community built around the places and projects that matter.</p>
        <Link className="button button-primary" href="/register">Join BuildLink</Link>
      </section>

      <footer className="site-footer shell">
        <Link className="wordmark" href="/">Build<span>Link</span></Link>
        <p>Connecting the people who design, engineer and build.</p>
        <div><Link href="/about">About</Link><Link href="/faq">FAQ</Link><Link href="/contact">Contact</Link><Link href="/privacy">Privacy</Link><Link href="/terms">Terms</Link></div>
      </footer>
    </main>
  );
}

import Link from "next/link";
import {
  ArrowUpRight,
  BriefcaseBusiness,
  Building2,
  ChevronRight,
  Compass,
  Landmark,
  MapPin,
  Search,
  Trees,
  UsersRound,
} from "lucide-react";

const categories = [
  ["Architects", "Shape spaces, cities and the everyday.", Landmark],
  ["Interior Designers", "Create places that work beautifully.", Compass],
  ["Civil Engineers", "Deliver resilient built infrastructure.", Building2],
  ["Structural Engineers", "Make ambitious structures stand strong.", BriefcaseBusiness],
  ["Contractors", "Turn design intent into reality.", UsersRound],
  ["Landscape Architects", "Connect buildings, people and nature.", Trees],
  ["Urban Planners", "Plan better places at every scale.", MapPin],
] as const;

const professionals = [
  { name: "Aarav Mehta", role: "Architect", focus: "Residential & Hospitality", experience: "8 years" },
  { name: "Nandini Rao", role: "Interior Designer", focus: "Workplace & Retail", experience: "6 years" },
  { name: "Kabir Shah", role: "Structural Engineer", focus: "Concrete & Steel", experience: "10 years" },
] as const;

const jobs = [
  ["Project Architect", "Aperture Studio", "Mumbai", "Full-time"],
  ["Junior Structural Engineer", "Axis Buildworks", "Navi Mumbai", "Full-time"],
  ["Interior Design Intern", "Form & Field", "Mumbai", "Internship"],
] as const;

export default function HomePage() {
  return (
    <main>
      <header className="site-header shell">
        <Link className="wordmark" href="/" aria-label="BuildLink home">Build<span>Link</span></Link>
        <nav aria-label="Primary navigation">
          <Link href="/professionals">Find professionals</Link>
          <Link href="/companies">Companies</Link>
          <Link href="/jobs">Jobs</Link>
          <Link href="/about">About</Link>
        </nav>
        <div className="header-actions">
          <Link className="text-link" href="/login">Sign in</Link>
          <Link className="button button-primary" href="/register">Join BuildLink</Link>
        </div>
      </header>

      <section className="hero shell">
        <div className="hero-copy">
          <p className="eyebrow">The AEC professional network</p>
          <h1>Connecting the people who <em>design, engineer</em> and build.</h1>
          <p className="lede">Discover the people and studios shaping the built environment. Find collaborators, career opportunities and the right expertise for your next project.</p>
          <div className="hero-actions">
            <Link className="button button-primary" href="/professionals">Find a professional <ArrowUpRight size={17} /></Link>
            <Link className="button button-quiet" href="/jobs">Explore jobs</Link>
          </div>
        </div>
        <aside className="hero-panel" aria-label="Search BuildLink">
          <p className="panel-label">Explore BuildLink</p>
          <div className="mode-tabs" role="tablist" aria-label="Search type">
            <button type="button" role="tab" aria-selected="true">Professionals</button>
            <button type="button" role="tab" aria-selected="false">Companies</button>
            <button type="button" role="tab" aria-selected="false">Jobs</button>
          </div>
          <form className="search-form">
            <label>
              What are you looking for?
              <span className="input-wrap"><Search size={18} /><input placeholder="Architects, studios, skills…" /></span>
            </label>
            <label>
              Location
              <span className="input-wrap"><MapPin size={18} /><select defaultValue="mumbai"><option value="mumbai">Mumbai, Maharashtra</option></select></span>
            </label>
            <button className="button button-primary" type="submit">Search BuildLink</button>
          </form>
        </aside>
      </section>

      <section className="section shell" aria-labelledby="categories-heading">
        <div className="section-heading">
          <div><p className="eyebrow">Built for the industry</p><h2 id="categories-heading">Every discipline, one connected practice.</h2></div>
          <Link className="arrow-link" href="/professionals">Browse all professionals <ChevronRight size={18} /></Link>
        </div>
        <div className="category-grid">
          {categories.map(([name, description, Icon]) => (
            <Link className="category-card" href="/professionals" key={name}>
              <Icon aria-hidden="true" size={25} strokeWidth={1.5} />
              <h3>{name}</h3><p>{description}</p><ArrowUpRight className="card-arrow" size={17} />
            </Link>
          ))}
        </div>
      </section>

      <section className="feature-band">
        <div className="shell section">
          <div className="section-heading">
            <div><p className="eyebrow">For your next project</p><h2>Meet the people behind considered work.</h2></div>
            <Link className="arrow-link" href="/professionals">View professionals <ChevronRight size={18} /></Link>
          </div>
          <div className="professional-grid">
            {professionals.map((person, index) => (
              <article className="person-card" key={person.name}>
                <div className={"portrait portrait-" + index} aria-hidden="true"><span>{person.name.split(" ").map((part) => part[0]).join("")}</span></div>
                <div className="person-content"><p className="role">{person.role} · Mumbai</p><h3>{person.name}</h3><p>{person.focus}</p><small>{person.experience} experience</small></div>
              </article>
            ))}
          </div>
        </div>
      </section>

      <section className="section shell split-section">
        <div><p className="eyebrow">Career opportunities</p><h2>Work worth building towards.</h2><p className="lede">Explore roles at studios, consultancies and construction companies doing meaningful work across Mumbai.</p><Link className="button button-outline" href="/jobs">View all jobs <ArrowUpRight size={17} /></Link></div>
        <div className="job-list">
          {jobs.map(([title, company, place, type]) => <Link href="/jobs" className="job-row" key={title}><div><p className="role">{company}</p><h3>{title}</h3><p><MapPin size={14} /> {place} · {type}</p></div><ChevronRight size={20} /></Link>)}
        </div>
      </section>

      <section className="join-band shell">
        <p className="eyebrow">Build your presence</p><h2>Your work belongs in the conversation.</h2>
        <p>Join a professional community built around the places and projects that matter.</p>
        <Link className="button button-light" href="/register">Join the network <ArrowUpRight size={17} /></Link>
      </section>

      <footer className="site-footer shell">
        <Link className="wordmark" href="/">Build<span>Link</span></Link>
        <p>Connecting the people who design, engineer and build.</p>
        <div><Link href="/privacy">Privacy</Link><Link href="/terms">Terms</Link><Link href="/contact">Contact</Link></div>
      </footer>
    </main>
  );
}

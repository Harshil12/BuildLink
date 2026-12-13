"use client";
import { useEffect, useState, type FormEvent } from "react";
import Link from "next/link";
import { clearFormValidation, validateRequiredText } from "../lib/form-validation";
import { actionError } from "../lib/api-errors";
import { PortfolioMediaEditor } from "./portfolio-media-editor";
import { ProjectCollaborators } from "./project-collaborators";
type Owner = { id: string; name: string; type: "professional" | "company" };
type Project = { id: string; professionalProfileId: string | null; companyId: string | null; title: string; description: string; location: string; category: string; completionYear: number | null; projectStatus: string | null; services: string | null; collaborators: string | null; areaSquareMetres: number | null; isPublished: boolean; version: string };
export function PortfolioEditor() {
  const [owners, setOwners] = useState<Owner[]>([]);
  const [projects, setProjects] = useState<Project[]>([]);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [revision, setRevision] = useState(0);
  const [selected, setSelected] = useState<Project | null>(null);
  const [message, setMessage] = useState("Loading portfolio…");
  const [ready, setReady] = useState(false);
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    const controller = new AbortController();
    Promise.all(["/api/v1/professional-profile/me", "/api/v1/companies/mine", `/api/v1/portfolio-projects/mine/page?page=${page}`]
      .map(url => fetch(url, { signal: controller.signal, cache: "no-store" })))
      .then(async ([profileResponse, companiesResponse, projectsResponse]) => {
        if (profileResponse.status === 401 || !companiesResponse.ok || !projectsResponse.ok || (!profileResponse.ok && profileResponse.status !== 404)) throw new Error();
        const available: Owner[] = [];
        if (profileResponse.ok) { const profile = await profileResponse.json() as { id: string; fullName: string }; available.push({ id: profile.id, name: profile.fullName, type: "professional" }); }
        const companies = await companiesResponse.json() as { id: string; name: string }[];
        available.push(...companies.map(company => ({ ...company, type: "company" as const })));
        const result = await projectsResponse.json() as { items: Project[]; total: number };
        setOwners(available); setProjects(result.items); setTotal(result.total); setReady(true);
        setMessage(current => current === "Loading portfolio…" ? "" : current);
      }).catch(() => { if (!controller.signal.aborted) setMessage("Sign in to manage your portfolio."); });
    return () => controller.abort();
  }, [page, revision]);
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (!validateRequiredText(event.currentTarget)) return; setBusy(true); setMessage("");
    const data = new FormData(event.currentTarget);
    const owner = owners.find(item => item.id === data.get("owner"));
    if (!owner && !selected) { setMessage("Choose a profile or company."); setBusy(false); return; }
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (csrfResponse.status === 429) { setMessage("Too many requests. Wait a minute, then try saving again; your entries are still here."); return; }
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const year = String(data.get("completionYear") ?? "");
      const body = { title: data.get("title"), description: data.get("description"), location: data.get("location"),
        category: data.get("category"), completionYear: year ? Number(year) : null, hasPublicationRights: data.get("rights") === "on",
        projectStatus: data.get("projectStatus") || null, services: data.get("services"), collaborators: data.get("collaborators"),
        areaSquareMetres: data.get("areaSquareMetres") ? Number(data.get("areaSquareMetres")) : null,
        ...(selected ? { isPublished: data.get("isPublished") === "on", version: selected.version } :
          { professionalProfileId: owner?.type === "professional" ? owner.id : null, companyId: owner?.type === "company" ? owner.id : null }) };
      const response = await fetch("/api/v1/portfolio-projects" + (selected ? "/" + selected.id : ""), {
        method: selected ? "PUT" : "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify(body) });
      if (response.status === 409) { setMessage("This project changed elsewhere. Refresh before saving."); return; }
      if (!response.ok) { setMessage(actionError(response.status, "Unable to save the project. Please try again.")); return; }
      const project = await response.json() as Project;
      setProjects(current => [...current.filter(item => item.id !== project.id), project]); setSelected(project); setRevision(value => value + 1); setMessage("Project saved.");
    } catch { setMessage("Unable to save the project. Check your details and session."); }
    finally { setBusy(false); }
  }
  async function removeProject(project: Project) {
    if (!window.confirm("Delete this project and its images?")) return;
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/portfolio-projects/" + project.id, { method: "DELETE", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (!response.ok) throw new Error();
      setProjects(current => current.filter(item => item.id !== project.id)); setSelected(null); setRevision(value => value + 1); setMessage("Project deleted.");
    } catch { setMessage("Unable to delete the project."); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Your work</p><h1>Portfolio projects</h1>
      <p role="status" aria-live="polite">{message}</p>
      {ready && <><label>Project<select value={selected?.id ?? ""} onChange={event => setSelected(projects.find(project => project.id === event.target.value) ?? null)}>
        <option value="">Create a project</option>{selected && !projects.some(project => project.id === selected.id) && <option value={selected.id}>{selected.title} (current project)</option>}{projects.map(project => <option key={project.id} value={project.id}>{project.title}</option>)}</select></label>
        <nav aria-label="Portfolio project pages"><button type="button" disabled={page <= 1} onClick={() => { setSelected(null); setPage(value => value - 1); }}>Previous</button> <span>Page {page} · {total} projects</span> <button type="button" disabled={page * 25 >= total} onClick={() => { setSelected(null); setPage(value => value + 1); }}>Next</button></nav>
        <form key={selected?.id ?? "new"} className="account-form" onSubmit={save} onInput={clearFormValidation}>
          {!selected && <label>Profile or company<select name="owner" required defaultValue=""><option value="" disabled>Select owner</option>
            {owners.map(owner => <option key={owner.type + owner.id} value={owner.id}>{owner.name} ({owner.type})</option>)}</select></label>}
          <label>Project title<input name="title" required maxLength={160} defaultValue={selected?.title} /></label>
          <label>Category<input name="category" required maxLength={100} defaultValue={selected?.category} /></label>
          <label>Location<input name="location" required maxLength={160} defaultValue={selected?.location} /></label>
          <label>Completion year (optional)<input name="completionYear" type="number" min={1800} max={2100} defaultValue={selected?.completionYear ?? ""} /></label>
          <label>Project status (optional)<select name="projectStatus" defaultValue={selected?.projectStatus ?? ""}><option value="">Not specified</option><option>Planned</option><option>In progress</option><option>Completed</option></select></label>
          <label>Project area in square metres (optional)<input name="areaSquareMetres" type="number" min="0.01" max="999999999999.99" step="0.01" defaultValue={selected?.areaSquareMetres ?? ""} /></label>
          <label>Services provided (optional)<textarea name="services" maxLength={1000} rows={3} defaultValue={selected?.services ?? ""} /></label>
          <label>Project collaborators (optional)<textarea name="collaborators" maxLength={1000} rows={3} defaultValue={selected?.collaborators ?? ""} /></label>
          <label>Description<textarea name="description" required maxLength={5000} rows={6} defaultValue={selected?.description} /></label>
          <label className="checkbox-label"><input type="checkbox" name="rights" required /> I have permission to publish this project content.</label>
          {selected && <label className="checkbox-label"><input type="checkbox" name="isPublished" defaultChecked={selected.isPublished} /> Publish this project</label>}
          <button className="button button-primary" disabled={busy}>{busy ? "Saving…" : selected ? "Save project" : "Create draft"}</button>
        </form>{selected?.isPublished && <p><Link href={"/portfolio/" + selected.id}>View public project</Link></p>}
        {selected && <PortfolioMediaEditor key={"media-" + selected.id} projectId={selected.id} />}
        {selected && <ProjectCollaborators key={"collaborators-" + selected.id} projectId={selected.id} />}
        {selected && <button type="button" className="button button-quiet" onClick={() => void removeProject(selected)}>Delete project</button>}
      </>}
    </section></main>;
}

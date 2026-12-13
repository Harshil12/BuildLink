"use client";
import { useEffect, useState } from "react";
import Link from "next/link";
import { StatusHistory } from "./status-history";
import { SharedProfileEntries } from "./shared-profile-entries";
import { actionError } from "../lib/api-errors";
type Applicant = { id: string; status: string; coverLetter: string; fullName: string; headline: string; version: string; hasResume: boolean; publicProfileSlug: string | null; hasSharedProfile: boolean; isAnonymized: boolean };
type Page = { items: Applicant[]; total: number; pageSize: number };
type CandidateProfile = { fullName: string; headline: string; city: string; state: string; country: string; yearsExperience: number | null; biography: string; website: string | null; entries: { kind: string; title: string; organisation: string; description: string; startYear: number | null; endYear: number | null }[] };
const transitions: Record<string, string[]> = {
  Submitted: ["Under Review", "Shortlisted", "Rejected"], "Under Review": ["Shortlisted", "Rejected"],
  Shortlisted: ["Interview", "Rejected"], Interview: ["Offered", "Rejected"], Offered: ["Hired", "Rejected"],
};
export function ApplicantList({ companyId, jobId }: { companyId: string; jobId: string }) {
  const [items, setItems] = useState<Applicant[]>([]);
  const [message, setMessage] = useState("Loading applicants…");
  const [profiles, setProfiles] = useState<Record<string, CandidateProfile>>({});
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const base = "/api/v1/companies/" + companyId + "/jobs/" + jobId + "/applications";
  useEffect(() => {
    const controller = new AbortController();
    fetch(base + "/page?page=" + page, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); const result = await response.json() as Page; setItems(result.items); setTotal(result.total); setProfiles({}); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Unable to load applicants."); });
    return () => controller.abort();
  }, [base, page]);
  async function change(item: Applicant, status: string) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) { setMessage(actionError(csrfResponse.status, "Unable to obtain a security token.")); return; }
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch(base + "/" + item.id + "/status", { method: "POST",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify({ status, version: item.version }) });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to update the application status.")); return; }
      const updated = await response.json() as { status: string; version: string };
      setItems(current => current.map(existing => existing.id === item.id ? { ...existing, ...updated } : existing));
      setMessage("Status updated.");
    } catch { setMessage("Unable to update status. Refresh and try again."); }
  }
  async function loadProfile(item: Applicant) {
    try {
      const response = await fetch(base + "/" + item.id + "/profile", { cache: "no-store" });
      if (!response.ok) throw new Error();
      const profile = await response.json() as CandidateProfile;
      setProfiles(current => ({ ...current, [item.id]: profile }));
      setMessage("");
    } catch { setMessage("The candidate profile is unavailable or sharing has stopped."); }
  }
  return <section><h2>Applicants</h2><p role="status" aria-live="polite">{message}</p>
    {!message && items.length === 0 && <p>No applications yet.</p>}
    {items.map(item => <article className="discovery-result" key={item.id}>
      <h3>{item.fullName}</h3><p>{item.headline} · {item.status}</p>
      {item.isAnonymized && <p>This account was deleted. The historical application status is retained without applicant details.</p>}
      <StatusHistory endpoint={"/api/v1/applications/" + item.id + "/history"} />
      {item.publicProfileSlug && <p><Link href={"/professionals/" + encodeURIComponent(item.publicProfileSlug)}>View public profile</Link></p>}
      {item.hasSharedProfile && <button type="button" className="button button-quiet" onClick={() => void loadProfile(item)}>View shared profile</button>}
      {profiles[item.id] && <section aria-label={"Shared profile for " + item.fullName}><p>{profiles[item.id].city}, {profiles[item.id].state}, {profiles[item.id].country}</p>
        {profiles[item.id].yearsExperience !== null && <p>Experience: {profiles[item.id].yearsExperience} years</p>}
        <p className="profile-biography">{profiles[item.id].biography}</p>
        {profiles[item.id].website && <p><a href={profiles[item.id].website ?? undefined} target="_blank" rel="noopener noreferrer">Professional website</a></p>}
        <SharedProfileEntries endpoint={base + "/" + item.id + "/profile"} />
      </section>}
      {item.coverLetter && <p className="profile-biography">{item.coverLetter}</p>}
      {item.hasResume && <p><a href={base + "/" + item.id + "/resume"}>Download resume</a></p>}
      {!item.isAnonymized && (transitions[item.status] ?? []).map(next => <button key={next} type="button" className="button button-quiet" onClick={() => void change(item, next)}>{next}</button>)}
    </article>)}
    <nav className="pagination" aria-label="Applicant pages">{page > 1 && <button type="button" onClick={() => setPage(value => value - 1)}>Previous</button>}
      {page * 25 < total && <button type="button" onClick={() => setPage(value => value + 1)}>Next</button>}</nav>
  </section>;
}

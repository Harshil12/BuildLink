"use client";
import { useEffect, useState } from "react";
import Link from "next/link";
type Account = { email: string; roles: string[] };
type Profile = { id: string; biography: string; isPublished: boolean };
type ChecklistItem = { label: string; done: boolean; href: string };
type Summary = { applications: number; openSentEnquiries: number; openReceivedEnquiries: number; unreadNotifications: number; savedJobs: number; savedProfessionals: number; savedCompanies: number; companyJobs: number; companyApplications: number };
type IntendedUse = "Professional" | "Company" | "Client";
type Onboarding = { intendedUse: IntendedUse };
export function AccountDashboard() {
  const [account, setAccount] = useState<Account | null>(null);
  const [message, setMessage] = useState("Loading your account…");
  const [loading, setLoading] = useState(true);
  const [checklist, setChecklist] = useState<ChecklistItem[] | null>(null);
  const [summary, setSummary] = useState<Summary | null>(null);
  const [intendedUse, setIntendedUse] = useState<IntendedUse | null>(null);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/auth/me", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (response.status === 401) { setMessage("Sign in to view your account."); return; } if (!response.ok) throw new Error(); setAccount(await response.json() as Account); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Your account could not be loaded. Please try again."); })
      .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, []);
  useEffect(() => {
    if (!account) return;
    const controller = new AbortController();
    async function loadChecklist() {
      try {
        const [profileResponse, qualificationsResponse, experienceResponse] = await Promise.all([
          fetch("/api/v1/professional-profile/me", { cache: "no-store", signal: controller.signal }),
          fetch("/api/v1/profile-entries/mine/page?kind=Qualification", { cache: "no-store", signal: controller.signal }),
          fetch("/api/v1/profile-entries/mine/page?kind=Experience", { cache: "no-store", signal: controller.signal }),
        ]);
        if ((!profileResponse.ok && profileResponse.status !== 404) || !qualificationsResponse.ok || !experienceResponse.ok) throw new Error();
        const profile = profileResponse.ok ? await profileResponse.json() as Profile : null;
        const qualifications = await qualificationsResponse.json() as { total: number };
        const experience = await experienceResponse.json() as { total: number };
        let hasProject = false;
        if (profile) {
          const projectsResponse = await fetch(`/api/v1/portfolio-projects/mine/page?professionalProfileId=${encodeURIComponent(profile.id)}`, { cache: "no-store", signal: controller.signal });
          if (!projectsResponse.ok) throw new Error();
          hasProject = (await projectsResponse.json() as { total: number }).total > 0;
        }
        setChecklist([
          { label: "Create a professional profile", done: profile !== null, href: "/account/profile" },
          { label: "Add a biography", done: !!profile?.biography.trim(), href: "/account/profile" },
          { label: "Add a qualification or experience", done: qualifications.total > 0 || experience.total > 0, href: "/account/profile/details" },
          { label: "Add a portfolio project", done: hasProject, href: "/account/portfolio" },
          { label: "Publish your profile when ready", done: profile?.isPublished === true, href: "/account/profile" },
        ]);
      } catch { if (!controller.signal.aborted) setChecklist(null); }
    }
    void loadChecklist();
    fetch("/api/v1/account/onboarding", { cache: "no-store", signal: controller.signal })
      .then(async response => {
        if (!response.ok) throw new Error();
        const onboarding = await response.json() as Onboarding;
        if (["Professional", "Company", "Client"].includes(onboarding.intendedUse)) setIntendedUse(onboarding.intendedUse);
      }).catch(() => { if (!controller.signal.aborted) setIntendedUse(null); });
    fetch("/api/v1/account/summary", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setSummary(await response.json() as Summary); })
      .catch(() => { if (!controller.signal.aborted) setSummary(null); });
    return () => controller.abort();
  }, [account]);
  async function logout() {
    try {
      const response = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!response.ok) throw new Error();
      const csrf = await response.json() as { token: string };
      const result = await fetch("/api/v1/auth/logout", { method: "POST", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (!result.ok) throw new Error();
      setAccount(null); setChecklist(null); setSummary(null); setIntendedUse(null); setMessage("You have signed out.");
    } catch { setMessage("Unable to sign out. Please try again."); }
  }
  return <main className="account-page account-dashboard"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Your workspace</p><h1>Your account</h1>
      <p role="status" aria-live="polite">{message}</p>
      {!account ? !loading && <p><Link className="button button-primary" href="/login">Sign in</Link></p> : <>
        <p>Signed in as {account.email}</p>
        {intendedUse && <section aria-labelledby="suggested-actions"><h2 id="suggested-actions">Suggested for you</h2>
          {intendedUse === "Professional" && <ul><li><Link href="/account/profile">Manage your professional profile</Link></li><li><Link href="/jobs">Explore jobs</Link></li><li><Link href="/account/applications">Track your applications</Link></li></ul>}
          {intendedUse === "Company" && <ul><li><Link href="/account/companies">Manage your companies</Link></li><li><Link href="/account/jobs">Manage jobs and applicants</Link></li><li><Link href="/professionals">Find professionals</Link></li></ul>}
          {intendedUse === "Client" && <ul><li><Link href="/professionals">Find professionals</Link></li><li><Link href="/companies">Find companies</Link></li><li><Link href="/account/enquiries">Track your enquiries</Link></li></ul>}
          <p><Link href="/account/onboarding">Change your account preferences</Link></p>
        </section>}
        {summary && <section aria-labelledby="account-summary"><h2 id="account-summary">Your activity</h2><ul>
          <li><Link href="/account/applications">Applications excluding withdrawn: {summary.applications}</Link></li>
          <li><Link href="/account/enquiries">Open enquiries sent: {summary.openSentEnquiries}; received: {summary.openReceivedEnquiries}</Link></li>
          <li><Link href="/account/notifications">Unread notifications: {summary.unreadNotifications}</Link></li>
          <li><Link href="/account/saved">Saved jobs: {summary.savedJobs}; professionals: {summary.savedProfessionals}; companies: {summary.savedCompanies}</Link></li>
          <li><Link href="/account/jobs">Published company jobs: {summary.companyJobs}; company applications excluding withdrawn: {summary.companyApplications}</Link></li>
        </ul></section>}
        {checklist && <section aria-labelledby="profile-checklist"><h2 id="profile-checklist">Professional profile checklist</h2>
          <p>{checklist.filter(item => item.done).length} of {checklist.length} suggested steps completed</p>
          <ul>{checklist.map(item => <li key={item.label}>{item.done ? "Completed: " : "To do: "}<Link href={item.href}>{item.label}</Link></li>)}</ul>
        </section>}
        <h2 className="account-tools-heading">Your tools</h2><nav aria-label="Account navigation" className="account-navigation">
          <Link href="/account/profile">Professional profile</Link><Link href="/account/profile/details">Qualifications and experience</Link>
          <Link href="/account/portfolio">Portfolio</Link><Link href="/account/verification">Verification</Link>
          <Link href="/account/saved">Saved items</Link>
          <Link href="/account/notifications">Notifications</Link>
          <Link href="/account/invitations">Company invitations</Link>
          <Link href="/account/settings">Account settings</Link>
          <Link href="/account/onboarding">Account setup</Link>
          <Link href="/account/applications">Applications</Link><Link href="/account/enquiries">Enquiries</Link>
          <Link href="/account/resumes">Resumes</Link>
          <Link href="/account/companies">Companies</Link><Link href="/account/jobs">Manage jobs</Link>
          {account.roles.includes("Administrator") && <Link href="/admin">Administration</Link>}
        </nav>
        <button type="button" className="button button-quiet" onClick={() => void logout()}>Sign out</button>
      </>}
    </section></main>;
}

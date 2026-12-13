"use client";
import { useEffect, useState } from "react";
import Link from "next/link";
import { StatusHistory } from "./status-history";
type Application = { id: string; jobId: string; status: string; version: string; createdAtUtc: string; shareProfileWithEmployer: boolean };
type Page = { items: Application[]; total: number; pageSize: number };
export function ApplicationList() {
  const [items, setItems] = useState<Application[]>([]);
  const [status, setStatus] = useState("Loading applications…");
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/applications/mine/page?page=" + page, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); const result = await response.json() as Page; setItems(result.items); setTotal(result.total); setStatus(""); })
      .catch(() => { if (!controller.signal.aborted) setStatus("Sign in to view applications."); });
    return () => controller.abort();
  }, [page]);
  async function withdraw(item: Application) {
    setStatus("");
    try {
      const tokenResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!tokenResponse.ok) throw new Error();
      const token = await tokenResponse.json() as { token: string };
      const response = await fetch("/api/v1/applications/" + item.id + "/withdraw", {
        method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": token.token },
        body: JSON.stringify({ version: item.version }),
      });
      if (!response.ok) throw new Error();
      const updated = await response.json() as Application;
      setItems(current => current.map(existing => existing.id === updated.id ? updated : existing)); setStatus("Application withdrawn.");
    } catch { setStatus("Unable to withdraw. Refresh and try again."); }
  }
  async function revokeSharing(item: Application) {
    try {
      const tokenResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!tokenResponse.ok) throw new Error();
      const token = await tokenResponse.json() as { token: string };
      const response = await fetch("/api/v1/applications/" + item.id + "/revoke-profile-sharing", { method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": token.token }, body: JSON.stringify({ version: item.version }) });
      if (!response.ok) throw new Error();
      const updated = await response.json() as Application;
      setItems(current => current.map(existing => existing.id === updated.id ? updated : existing)); setStatus("Profile sharing stopped for this application.");
    } catch { setStatus("Unable to stop profile sharing. Refresh and try again."); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Professional account</p><h1>Applications</h1>
      <p role="status" aria-live="polite">{status}</p>
      {!status && items.length === 0 && <p>You have no applications yet.</p>}
      {items.map(item => <article className="discovery-result" key={item.id}><p><Link href={"/jobs/" + item.jobId}>View job</Link> · {item.status}</p>
        <StatusHistory endpoint={"/api/v1/applications/" + item.id + "/history"} />
        {item.shareProfileWithEmployer && item.status !== "Withdrawn" && <><p>Profile shared with employer.</p><button className="button button-quiet" type="button" onClick={() => void revokeSharing(item)}>Stop sharing profile</button></>}
        {!(["Withdrawn", "Hired", "Rejected"].includes(item.status)) && <button className="button button-quiet" onClick={() => void withdraw(item)}>Withdraw</button>}
      </article>)}
      <nav className="pagination" aria-label="Application pages">{page > 1 && <button type="button" onClick={() => setPage(value => value - 1)}>Previous</button>}
        {page * 25 < total && <button type="button" onClick={() => setPage(value => value + 1)}>Next</button>}</nav>
    </section></main>;
}

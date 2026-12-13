"use client";
import { useEffect, useState, type FormEvent } from "react";
import { actionError } from "../lib/api-errors";
import Image from "next/image";

type Kind = "professionals" | "companies" | "jobs" | "portfolio";
type Content = { id: string; name: string; isPublished: boolean; isSuppressed: boolean; version: string };
type Detail = Content & { description: string; context: string; kind: Kind; media: { id: string; label: string }[] | null };
type Result = { items: Content[]; page: number; pageSize: number; total: number };
export function AdminModeration() {
  const [kind, setKind] = useState<Kind>("professionals");
  const [query, setQuery] = useState("");
  const [page, setPage] = useState(1);
  const [revision, setRevision] = useState(0);
  const [result, setResult] = useState<Result | null>(null);
  const [message, setMessage] = useState("Loading content…");
  const [detail, setDetail] = useState<Detail | null>(null);
  useEffect(() => {
    const controller = new AbortController();
    const params = new URLSearchParams({ kind, page: String(page) });
    if (query) params.set("q", query);
    fetch("/api/v1/admin/moderation?" + params, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setResult(await response.json() as Result); setMessage(current => current === "Loading content…" ? "" : current); })
      .catch(() => { if (!controller.signal.aborted) { setResult(null); setMessage("Unable to load content."); } });
    return () => controller.abort();
  }, [kind, query, page, revision]);
  function search(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); const data = new FormData(event.currentTarget);
    const requested = data.get("kind");
    if (requested !== "professionals" && requested !== "companies" && requested !== "jobs" && requested !== "portfolio") return;
    setKind(requested); setQuery(String(data.get("q") ?? "").trim()); setPage(1); setDetail(null); setMessage("");
  }
  async function loadDetail(item: Content) {
    try {
      const base = `/api/v1/admin/moderation/${kind}/${item.id}`;
      const response = await fetch(base, { cache: "no-store" });
      if (!response.ok) throw new Error();
      const content = await response.json() as Omit<Detail, "kind" | "media">;
      const mediaResponse = kind === "jobs" ? null : await fetch(base + "/media", { cache: "no-store" });
      const media = mediaResponse ? mediaResponse.ok ? await mediaResponse.json() as { id: string; label: string }[] : null : [];
      setDetail({ ...content, kind, media }); setMessage("");
    } catch { setDetail(null); setMessage("Unable to load content for review."); }
  }
  async function moderate(event: FormEvent<HTMLFormElement>, item: Content) {
    event.preventDefault();
    const action = item.isSuppressed ? "restore" : "unpublish";
    const reason = String(new FormData(event.currentTarget).get("reason") ?? "");
    try {
      const tokenResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!tokenResponse.ok) throw new Error();
      const token = await tokenResponse.json() as { token: string };
      const response = await fetch(`/api/v1/admin/moderation/${kind}/${item.id}/decision`, { method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": token.token }, body: JSON.stringify({ action, reason, version: item.version }) });
      if (response.status === 409) { setDetail(null); setRevision(value => value + 1); setMessage("This content changed. Review the latest version before deciding."); return; }
      if (!response.ok) { setMessage(actionError(response.status, "Unable to update this item.")); return; }
      setDetail(null); setRevision(value => value + 1); setMessage("Moderation action saved.");
    } catch { setMessage("Unable to update this item. Refresh and try again."); }
  }
  return <section><h2>Content moderation</h2><p>Restoring allows publishing again; it does not publish automatically.</p>
    <form className="account-form" onSubmit={search}><label>Type<select name="kind" defaultValue={kind}>
      <option value="professionals">Professionals</option><option value="companies">Companies</option><option value="jobs">Jobs</option><option value="portfolio">Portfolio projects</option>
    </select></label><label>Name or title<input name="q" type="search" maxLength={100} defaultValue={query} /></label><button className="button button-quiet">Search content</button></form>
    <p role="status" aria-live="polite">{message}</p>{result && <><p>{result.total} items found</p>
      {result.items.length === 0 && <p>No matching content.</p>}{result.items.map(item => <article className="discovery-result" key={item.id}>
        <h3>{item.name}</h3><p>{item.isSuppressed ? "Suppressed" : item.isPublished ? "Published" : "Draft"}</p>
        <button type="button" className="button button-quiet" onClick={() => void loadDetail(item)}>Review content</button>
        {detail?.id === item.id && detail.kind === kind && <section aria-label={`Review ${item.name}`}><p>{detail.context}</p><p className="profile-biography">{detail.description || "No description provided."}</p>
          {detail.media === null && <p>Images could not be loaded.</p>}
          {detail.media?.map((media, index) => <figure key={media.id}><Image src={`/api/v1/admin/moderation/${kind}/${item.id}/media/${media.id}`} alt={media.label || `Image ${index + 1} for ${item.name}`} width={640} height={400} unoptimized className="portfolio-image" />{media.label && <figcaption>{media.label}</figcaption>}</figure>)}
        </section>}
        <form className="account-form" onSubmit={event => void moderate(event, item)}><label>Reason for {item.name}<textarea name="reason" required maxLength={1000} rows={2} /></label>
          <button type="submit" className="button button-quiet">{item.isSuppressed ? "Restore publishing" : "Unpublish and suppress"}</button></form>
      </article>)}<nav className="pagination" aria-label="Moderation results pages">{page > 1 && <button type="button" onClick={() => setPage(value => value - 1)}>Previous</button>}
        {page * result.pageSize < result.total && <button type="button" onClick={() => setPage(value => value + 1)}>Next</button>}</nav></>}
  </section>;
}

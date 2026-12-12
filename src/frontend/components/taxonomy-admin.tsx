"use client";
import { useEffect, useState, type FormEvent } from "react";
import { actionError } from "../lib/api-errors";
type Category = { id: string; name: string };
type Item = { id: string; name: string; categoryId: string | null; isActive: boolean };
type Page = { items: Item[]; page: number; pageSize: number; total: number };
export function TaxonomyAdmin({ categories }: { categories: Category[] }) {
  const [kind, setKind] = useState<"skills" | "specialisations">("skills");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [revision, setRevision] = useState(0);
  const [data, setData] = useState<Page | null>(null);
  const [message, setMessage] = useState("Loading taxonomy…");
  useEffect(() => {
    const controller = new AbortController();
    const params = new URLSearchParams({ page: String(page), search });
    fetch(`/api/v1/admin/taxonomy/${kind}/page?${params}`, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setData(await response.json() as Page); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) { setData(null); setMessage("Unable to load taxonomy."); } });
    return () => controller.abort();
  }, [kind, search, page, revision]);
  async function submit(path: string, method: string, body: object) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/admin/taxonomy" + path, { method,
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify(body) });
      if (!response.ok) { setMessage(response.status === 409 ? "A matching entry already exists or changed. Refresh and try again." : actionError(response.status, "Unable to update taxonomy.")); return; }
      setRevision(value => value + 1); setMessage("Taxonomy updated.");
    } catch { setMessage("Unable to update taxonomy. Check for duplicate names."); }
  }
  function create(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); const form = new FormData(event.currentTarget);
    const category = event.currentTarget.elements.namedItem("categoryId");
    if (category instanceof HTMLSelectElement && ((form.get("kind") === "Specialisation") !== Boolean(form.get("categoryId")))) {
      category.setCustomValidity(form.get("kind") === "Specialisation" ? "Choose a category for this specialisation." : "Skills must not have a category."); category.reportValidity(); category.focus(); return;
    }
    void submit("", "POST", { kind: form.get("kind"), name: form.get("name"), categoryId: form.get("categoryId") || null });
  }
  function update(event: FormEvent<HTMLFormElement>, item: Item) {
    event.preventDefault(); const form = new FormData(event.currentTarget);
    void submit("/" + kind + "/" + item.id, "PUT", { name: form.get("name"), isActive: form.get("isActive") === "on" });
  }
  return <section><h2>Skills and specialisations</h2><p role="status" aria-live="polite">{message}</p>
    <form className="account-form" onSubmit={create}><label>Type<select name="kind"><option value="Skill">Skill</option><option value="Specialisation">Specialisation</option></select></label>
      <label>Name<input name="name" required maxLength={100} /></label><label>Category (only for specialisations)<select name="categoryId"><option value="">None</option>
        {categories.map(category => <option key={category.id} value={category.id}>{category.name}</option>)}</select></label><button className="button button-primary">Add</button></form>
    <label>Browse type<select value={kind} onChange={event => { setKind(event.target.value as typeof kind); setPage(1); }}><option value="skills">Skills</option><option value="specialisations">Specialisations</option></select></label>
    <label>Search taxonomy<input value={search} maxLength={100} onChange={event => { setSearch(event.target.value); setPage(1); }} /></label>
    {data && <>{data.items.length === 0 && <p>No matching items.</p>}{data.items.map(item =>
      <form key={item.id} className="account-form" onSubmit={event => update(event, item)}>
        <p>{kind}{item.categoryId ? " · " + (categories.find(category => category.id === item.categoryId)?.name ?? "Category") : ""}</p>
        <label>Name<input name="name" required maxLength={100} defaultValue={item.name} /></label>
        <label className="checkbox-label"><input name="isActive" type="checkbox" defaultChecked={item.isActive} /> Active</label>
        <button className="button button-quiet">Save</button></form>)}
      <nav aria-label="Taxonomy pages"><button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button> <span>Page {page} · {data.total} items</span> <button type="button" disabled={page * data.pageSize >= data.total} onClick={() => setPage(value => value + 1)}>Next</button></nav></>}
  </section>;
}

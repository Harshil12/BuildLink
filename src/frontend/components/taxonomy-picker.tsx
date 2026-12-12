"use client";
import { useEffect, useId, useState } from "react";
import type { PagedResult, TaxonomyOption } from "../lib/api-contracts";

type TaxonomyPage = PagedResult<TaxonomyOption>;
type Props = { kind: "skills" | "specialisations"; label: string; selected: string[]; onChange: (ids: string[]) => void; categoryId?: string; single?: boolean; name?: string };

export function TaxonomyPicker({ kind, label, selected, onChange, categoryId, single = false, name }: Props) {
  const id = useId();
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<TaxonomyPage | null>(null);
  const [known, setKnown] = useState<Record<string, string>>({});
  const [error, setError] = useState("");
  const selectedKey = selected.join(",");
  useEffect(() => {
    const controller = new AbortController();
    const params = new URLSearchParams({ page: String(page), search });
    if (categoryId) params.set("categoryId", categoryId);
    fetch(`/api/v1/${kind}/page?${params}`, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); const data = await response.json() as TaxonomyPage; setResult(data); setError(""); setKnown(previous => ({ ...previous, ...Object.fromEntries(data.items.map(item => [item.id, item.name])) })); })
      .catch(() => { if (!controller.signal.aborted) { setResult(null); setError(`Unable to load ${label.toLowerCase()}.`); } });
    return () => controller.abort();
  }, [kind, label, categoryId, page, search]);
  useEffect(() => {
    if (!selectedKey) return;
    const controller = new AbortController();
    fetch(`/api/v1/taxonomy/${kind}/lookup?${new URLSearchParams({ ids: selectedKey })}`, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); const items = await response.json() as TaxonomyOption[]; setKnown(previous => ({ ...previous, ...Object.fromEntries(items.map(item => [item.id, item.name])) })); })
      .catch(() => { if (!controller.signal.aborted) setError(`Unable to load selected ${label.toLowerCase()}.`); });
    return () => controller.abort();
  }, [kind, label, selectedKey]);
  function toggle(value: string) {
    onChange(selected.includes(value) ? selected.filter(item => item !== value) : single ? [value] : [...selected, value]);
  }
  return <fieldset><legend>{label}</legend>
    {name && <input type="hidden" name={name} value={selected[0] ?? ""} />}
    <label htmlFor={id}>Search {label.toLowerCase()}</label><input id={id} value={search} maxLength={100} onChange={event => { setSearch(event.target.value); setPage(1); }} />
    {error && <p role="alert">{error}</p>}
    {selected.length > 0 && <div><p>Selected:</p><ul>{selected.map(value => <li key={value}>{known[value] ?? "Selected item"} <button type="button" onClick={() => toggle(value)} aria-label={`Remove ${known[value] ?? "selected item"}`}>Remove</button></li>)}</ul></div>}
    {result && <>{result.items.length === 0 && <p>No matching options.</p>}{result.items.map(option => <label className="checkbox-label" key={option.id}><input type="checkbox" checked={selected.includes(option.id)} onChange={() => toggle(option.id)} /> {option.name}</label>)}
      <nav aria-label={`${label} pages`}><button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button> <span>Page {page} · {result.total} options</span> <button type="button" disabled={page * result.pageSize >= result.total} onClick={() => setPage(value => value + 1)}>Next</button></nav></>}
  </fieldset>;
}

export function TaxonomyFilter({ kind, label, name, value }: { kind: Props["kind"]; label: string; name: string; value?: string }) {
  const [selected, setSelected] = useState(value ? [value] : []);
  return <TaxonomyPicker kind={kind} label={label} name={name} single selected={selected} onChange={setSelected} />;
}

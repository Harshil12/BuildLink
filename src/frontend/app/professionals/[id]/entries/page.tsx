import Link from "next/link";
import { notFound } from "next/navigation";

type Entry = { id: string; kind: string; title: string; organisation: string; description: string; startYear: number | null; endYear: number | null };
type Result = { items: Entry[]; pageSize: number; total: number };
export const dynamic = "force-dynamic";
export const metadata = { title: "Professional profile details", robots: { index: false } };

export default async function ProfileDetailList({ params, searchParams }: { params: Promise<{ id: string }>; searchParams: Promise<{ page?: string }> }) {
  const { id } = await params;
  const input = (await searchParams).page;
  const page = input === undefined ? 1 : Number(input);
  if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(id) || !Number.isInteger(page) || page < 1 || page > 10000) notFound();
  const response = await fetch(`${process.env.API_ORIGIN ?? "http://localhost:8080"}/api/v1/professionals/${id}/entries/page?page=${page}`, { cache: "no-store" });
  if (!response.ok) throw new Error("Unable to load profile details.");
  const result = await response.json() as Result;
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link><section className="account-panel">
    <h1>Professional profile details</h1><p>{result.total} details</p>
    {result.items.length === 0 && <p>No details on this page.</p>}
    {result.items.map(entry => <article className="discovery-result" key={entry.id}><p>{entry.kind}</p><h2>{entry.title}</h2>
      <p>{entry.organisation}{entry.startYear ? ` · ${entry.startYear}` : ""}{entry.endYear ? `–${entry.endYear}` : ""}</p>
      {entry.description && <p className="profile-biography">{entry.description}</p>}</article>)}
    <nav aria-label="Profile detail result pages">{page > 1 && <Link href={`?page=${page - 1}`}>Previous</Link>} <span>Page {page}</span> {page * result.pageSize < result.total && <Link href={`?page=${page + 1}`}>Next</Link>}</nav>
  </section></main>;
}

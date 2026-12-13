"use client";
import { useState, type FormEvent } from "react";
import { useRouter } from "next/navigation";
export function HomeSearch() {
  const router = useRouter();
  const [mode, setMode] = useState("professionals");
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const query = new URLSearchParams();
    const keyword = String(form.get("q") ?? "").trim(), city = String(form.get("city") ?? "").trim();
    if (keyword) query.set("q", keyword);
    if (city) query.set("city", city);
    router.push("/" + mode + (query.size ? "?" + query.toString() : ""));
  }
  return <form className="search-form" onSubmit={submit}>
    <label>Search for<select name="mode" value={mode} onChange={event => setMode(event.target.value)}>
      <option value="professionals">Professionals</option><option value="companies">Companies</option><option value="jobs">Jobs</option>
    </select></label>
    <label>Keyword<input name="q" maxLength={100} placeholder={mode === "jobs" ? "Job title or skill" : mode === "companies" ? "Company or service" : "Name or profession"} /></label>
    <label>City<input name="city" maxLength={100} placeholder="Mumbai" /></label>
    <button className="button button-primary">Search BuildLink</button>
  </form>;
}

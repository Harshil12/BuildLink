"use client";
import { useEffect, useState } from "react";
import Link from "next/link";
import { StatusHistory } from "./status-history";
import type { Enquiry, PagedResult } from "../lib/api-contracts";
const transitions: Record<string, string[]> = {
  Submitted: ["Viewed", "Responded", "Declined"], Viewed: ["Responded", "Declined"],
  Responded: ["Accepted", "Declined", "Closed"], Accepted: ["Closed"], Declined: ["Closed"],
};
export function EnquiryList() {
  const [sent, setSent] = useState<Enquiry[]>([]);
  const [received, setReceived] = useState<Enquiry[]>([]);
  const [message, setMessage] = useState("Loading enquiries…");
  const [sentPage, setSentPage] = useState(1);
  const [receivedPage, setReceivedPage] = useState(1);
  const [sentTotal, setSentTotal] = useState(0);
  const [receivedTotal, setReceivedTotal] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    Promise.all(["/api/v1/enquiries/sent/page?page=" + sentPage, "/api/v1/enquiries/received/page?page=" + receivedPage].map(path => fetch(path, { signal: controller.signal, cache: "no-store" })))
      .then(async responses => { if (responses.some(response => !response.ok)) throw new Error();
        const sentResult = await responses[0].json() as PagedResult<Enquiry>; const receivedResult = await responses[1].json() as PagedResult<Enquiry>;
        setSent(sentResult.items); setSentTotal(sentResult.total); setReceived(receivedResult.items); setReceivedTotal(receivedResult.total); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Sign in to view enquiries."); });
    return () => controller.abort();
  }, [sentPage, receivedPage]);
  async function update(item: Enquiry, status: string) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) throw new Error();
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/enquiries/" + item.id + "/status", { method: "POST",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify({ status, version: item.version }) });
      if (!response.ok) throw new Error();
      const changed = await response.json() as Enquiry;
      setSent(current => current.map(x => x.id === changed.id ? changed : x));
      setReceived(current => current.map(x => x.id === changed.id ? changed : x));
      setMessage("Enquiry updated.");
    } catch { setMessage("Unable to update the enquiry. Refresh and try again."); }
  }
  function section(title: string, items: Enquiry[], isReceived: boolean) {
    return <section><h2>{title}</h2>{items.length === 0 && <p>No enquiries.</p>}
      {items.map(item => <article className="discovery-result" key={item.id}><h3>{item.title}</h3><p>{item.projectType} · {item.location} · {item.status}</p>
        {item.senderRemoved && <p>The sender&apos;s account was deleted and their enquiry details were removed.</p>}
        {item.recipientRemoved && <p>The recipient&apos;s account was deleted. This enquiry is closed.</p>}
        <StatusHistory endpoint={"/api/v1/enquiries/" + item.id + "/history"} />
        {item.budgetRange && <p>Budget: {item.budgetRange}</p>}{item.timeline && <p>Timeline: {item.timeline}</p>}
        {item.contactEmail && <p>Contact email: <a href={"mailto:" + encodeURIComponent(item.contactEmail)}>{item.contactEmail}</a></p>}
        {item.contactEmail && <p>Preferred contact: {item.preferredContactMethod ?? "Email"}</p>}
        {item.contactPhone && <p>Contact phone: <a href={"tel:" + item.contactPhone}>{item.contactPhone}</a></p>}
        <p className="profile-biography">{item.description}</p>
        {(isReceived ? transitions[item.status] ?? [] : item.status === "Closed" ? [] : ["Closed"])
          .map(next => <button key={next} type="button" className="button button-quiet" onClick={() => void update(item, next)}>{next === "Closed" ? "Close" : next}</button>)}
      </article>)}<nav className="pagination" aria-label={title + " enquiry pages"}>
        {(isReceived ? receivedPage : sentPage) > 1 && <button type="button" onClick={() => isReceived ? setReceivedPage(value => value - 1) : setSentPage(value => value - 1)}>Previous</button>}
        {(isReceived ? receivedPage * 25 < receivedTotal : sentPage * 25 < sentTotal) && <button type="button" onClick={() => isReceived ? setReceivedPage(value => value + 1) : setSentPage(value => value + 1)}>Next</button>}
      </nav></section>;
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Your account</p><h1>Enquiries</h1>
      <p role="status" aria-live="polite">{message}</p>{section("Sent", sent, false)}{section("Received", received, true)}
    </section></main>;
}

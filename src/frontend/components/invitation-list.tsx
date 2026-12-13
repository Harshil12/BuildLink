"use client";
import { useEffect, useState } from "react";
import Link from "next/link";
import { actionError } from "../lib/api-errors";
type Invitation = { id: string; companyName: string; role: string; version: string };
type Transfer = { id: string; companyName: string; version: string };
type Page<T> = { items: T[]; total: number; pageSize: number };
export function InvitationList() {
  const [items, setItems] = useState<Invitation[]>([]);
  const [transfers, setTransfers] = useState<Transfer[]>([]);
  const [invitationPage, setInvitationPage] = useState(1);
  const [transferPage, setTransferPage] = useState(1);
  const [invitationTotal, setInvitationTotal] = useState(0);
  const [transferTotal, setTransferTotal] = useState(0);
  const [revision, setRevision] = useState(0);
  const [message, setMessage] = useState("Loading invitations…");
  useEffect(() => {
    const controller = new AbortController();
    Promise.all([`/api/v1/account/invitations/page?page=${invitationPage}`, `/api/v1/account/ownership-transfers/page?page=${transferPage}`].map(url => fetch(url, { cache: "no-store", signal: controller.signal })))
      .then(async ([invitations, offers]) => {
        if (!invitations.ok || !offers.ok) throw new Error();
        const invitationResult = await invitations.json() as Page<Invitation>; const transferResult = await offers.json() as Page<Transfer>;
        setItems(invitationResult.items); setInvitationTotal(invitationResult.total); setTransfers(transferResult.items); setTransferTotal(transferResult.total);
        setMessage(current => current === "Loading invitations…" ? "" : current);
      })
      .catch(() => { if (!controller.signal.aborted) setMessage("Sign in to view invitations."); });
    return () => controller.abort();
  }, [invitationPage, transferPage, revision]);
  async function respond(item: Invitation, decision: "Accept" | "Decline") {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) { setMessage(actionError(csrfResponse.status, "Unable to obtain a security token.")); return; }
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/account/invitations/" + item.id + "/respond", { method: "POST",
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify({ decision, version: item.version }) });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to update the invitation.")); return; }
      setItems(current => current.filter(invitation => invitation.id !== item.id)); setRevision(value => value + 1); setMessage("Invitation updated.");
    } catch { setMessage("Unable to update the invitation. Refresh and try again."); }
  }
  async function respondTransfer(item: Transfer, decision: "Accept" | "Decline") {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) { setMessage(actionError(csrfResponse.status, "Unable to obtain a security token.")); return; }
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/ownership-transfers/" + item.id + "/respond", { method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify({ decision, version: item.version }) });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to update the ownership offer.")); return; }
      setTransfers(current => current.filter(transfer => transfer.id !== item.id)); setRevision(value => value + 1); setMessage("Ownership offer updated.");
    } catch { setMessage("Unable to update the ownership offer. Refresh and try again."); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Your account</p><h1>Company invitations</h1>
      <p role="status" aria-live="polite">{message}</p>{!message && items.length === 0 && <p>{invitationTotal ? "No invitations on this page. Use Previous to see earlier invitations." : "No pending invitations."}</p>}
      {items.map(item => <article className="discovery-result" key={item.id}><h3>{item.companyName}</h3><p>Role: {item.role}</p>
        <button className="button button-primary" type="button" onClick={() => void respond(item, "Accept")}>Accept</button>
        <button className="button button-quiet" type="button" onClick={() => void respond(item, "Decline")}>Decline</button></article>)}
      <nav aria-label="Invitation pages"><button type="button" disabled={invitationPage <= 1} onClick={() => setInvitationPage(value => value - 1)}>Previous</button> <span>Page {invitationPage} · {invitationTotal} invitations</span> <button type="button" disabled={invitationPage * 25 >= invitationTotal} onClick={() => setInvitationPage(value => value + 1)}>Next</button></nav>
      <h2>Ownership offers</h2>{transfers.length === 0 && <p>{transferTotal ? "No offers on this page. Use Previous to see earlier offers." : "No pending ownership offers."}</p>}
      {transfers.map(item => <article className="discovery-result" key={item.id}><h3>{item.companyName}</h3><p>Accepting makes you the company owner.</p>
        <button className="button button-primary" type="button" onClick={() => void respondTransfer(item, "Accept")}>Accept ownership</button>
        <button className="button button-quiet" type="button" onClick={() => void respondTransfer(item, "Decline")}>Decline</button></article>)}
      <nav aria-label="Ownership offer pages"><button type="button" disabled={transferPage <= 1} onClick={() => setTransferPage(value => value - 1)}>Previous</button> <span>Page {transferPage} · {transferTotal} offers</span> <button type="button" disabled={transferPage * 25 >= transferTotal} onClick={() => setTransferPage(value => value + 1)}>Next</button></nav>
    </section></main>;
}

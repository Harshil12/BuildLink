"use client";
import { useEffect, useState, type FormEvent } from "react";
import { actionError } from "../lib/api-errors";
type Member = { userId: string; email: string; role: string };
type Invitation = { id: string; email: string; role: string; version: string };
type Transfer = { id: string; toUserId: string; version: string };
type Page<T> = { items: T[]; total: number };
export function CompanyMembers({ companyId }: { companyId: string }) {
  const [members, setMembers] = useState<Member[]>([]);
  const [invitations, setInvitations] = useState<Invitation[]>([]);
  const [memberPage, setMemberPage] = useState(1);
  const [invitationPage, setInvitationPage] = useState(1);
  const [memberTotal, setMemberTotal] = useState(0);
  const [invitationTotal, setInvitationTotal] = useState(0);
  const [message, setMessage] = useState("");
  const [ready, setReady] = useState(false);
  const [transfer, setTransfer] = useState<Transfer | null>(null);
  async function load() {
    const [membersResponse, invitesResponse, transferResponse] = await Promise.all([
      fetch(`/api/v1/companies/${companyId}/members/page?page=${memberPage}`, { cache: "no-store" }),
      fetch(`/api/v1/companies/${companyId}/invitations/page?page=${invitationPage}`, { cache: "no-store" }),
      fetch("/api/v1/companies/" + companyId + "/ownership-transfer", { cache: "no-store" }),
    ]);
    if (!membersResponse.ok || !invitesResponse.ok || !transferResponse.ok) throw new Error();
    const membersResult = await membersResponse.json() as Page<Member>; const invitesResult = await invitesResponse.json() as Page<Invitation>;
    setMembers(membersResult.items); setMemberTotal(membersResult.total); setInvitations(invitesResult.items); setInvitationTotal(invitesResult.total); setReady(true);
    setTransfer(transferResponse.status === 204 ? null : await transferResponse.json() as Transfer);
  }
  useEffect(() => {
    const controller = new AbortController();
    Promise.all([`members/page?page=${memberPage}`, `invitations/page?page=${invitationPage}`, "ownership-transfer"].map(path => fetch("/api/v1/companies/" + companyId + "/" + path, { cache: "no-store", signal: controller.signal })))
      .then(async ([membersResponse, invitesResponse, transferResponse]) => {
        if (!membersResponse.ok || !invitesResponse.ok || !transferResponse.ok) throw new Error();
        const membersResult = await membersResponse.json() as Page<Member>; const invitesResult = await invitesResponse.json() as Page<Invitation>;
        setMembers(membersResult.items); setMemberTotal(membersResult.total); setInvitations(invitesResult.items); setInvitationTotal(invitesResult.total); setReady(true);
        setTransfer(transferResponse.status === 204 ? null : await transferResponse.json() as Transfer);
      }).catch(() => { if (!controller.signal.aborted) setMessage("Only the company owner can manage members."); });
    return () => controller.abort();
  }, [companyId, memberPage, invitationPage]);
  async function change(path: string, method: string, body?: object) {
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) { setMessage(actionError(csrfResponse.status, "Unable to obtain a security token.")); return; }
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/companies/" + companyId + "/" + path, { method,
        headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, ...(body ? { body: JSON.stringify(body) } : {}) });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to complete the request.")); return; }
      await load(); setMessage(path === "invitations" ? "If the account is eligible, an invitation was sent." : "Change saved.");
    } catch { setMessage("Unable to complete the request."); }
  }
  function invite(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    void change("invitations", "POST", { email: form.get("email"), role: form.get("role") });
  }
  async function cancelTransfer() {
    if (!transfer) return;
    try {
      const csrfResponse = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!csrfResponse.ok) { setMessage(actionError(csrfResponse.status, "Unable to obtain a security token.")); return; }
      const csrf = await csrfResponse.json() as { token: string };
      const response = await fetch("/api/v1/ownership-transfers/" + transfer.id + "/respond", { method: "POST", headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf.token }, body: JSON.stringify({ decision: "Cancel", version: transfer.version }) });
      if (!response.ok) { setMessage(actionError(response.status, "Unable to cancel the ownership offer.")); return; }
      await load(); setMessage("Ownership offer cancelled.");
    } catch { setMessage("Unable to cancel the ownership offer. Refresh and try again."); }
  }
  return <section><h2>Company members</h2><p role="status" aria-live="polite">{message}</p>
    {ready && <><p>Invite an existing confirmed BuildLink account. The person must accept before gaining access.</p>
      <form className="account-form" onSubmit={invite}><label>Email<input name="email" type="email" required maxLength={256} /></label>
        <label>Role<select name="role"><option>Recruiter</option><option>Administrator</option></select></label><button className="button button-primary">Invite</button></form>
      {members.map(member => <article className="discovery-result" key={member.userId}><p>{member.email} · {member.role}</p>
        {member.role !== "Owner" && <button className="button button-quiet" type="button" onClick={() => void change("members/" + encodeURIComponent(member.userId) + "/role", "PUT", { currentRole: member.role, role: member.role === "Recruiter" ? "Administrator" : "Recruiter" })}>
          Change role to {member.role === "Recruiter" ? "Administrator" : "Recruiter"}</button>}
        {member.role !== "Owner" && <button className="button button-quiet" type="button" onClick={() => void change("members/" + encodeURIComponent(member.userId), "DELETE")}>Remove member</button>}</article>)}
      {members.length === 0 && <p>{memberTotal ? "No members on this page. Use Previous to see earlier members." : "No members found."}</p>}
      <nav aria-label="Company member pages"><button type="button" disabled={memberPage <= 1} onClick={() => setMemberPage(value => value - 1)}>Previous</button> <span>Page {memberPage} · {memberTotal} members</span> <button type="button" disabled={memberPage * 25 >= memberTotal} onClick={() => setMemberPage(value => value + 1)}>Next</button></nav>
      <h3>Pending invitations</h3>{invitations.length === 0 ? <p>{invitationTotal ? "No invitations on this page. Use Previous to see earlier invitations." : "None pending."}</p> : invitations.map(invitation =>
        <article className="discovery-result" key={invitation.id}><p>{invitation.email} · {invitation.role}</p>
          <button className="button button-quiet" type="button" onClick={() => void change("invitations/" + invitation.id + "/revoke", "POST", { version: invitation.version })}>Revoke</button></article>)}
      <nav aria-label="Company pending invitation pages"><button type="button" disabled={invitationPage <= 1} onClick={() => setInvitationPage(value => value - 1)}>Previous</button> <span>Page {invitationPage} · {invitationTotal} invitations</span> <button type="button" disabled={invitationPage * 25 >= invitationTotal} onClick={() => setInvitationPage(value => value + 1)}>Next</button></nav>
      <h3>Transfer ownership</h3><p>Offer ownership to an existing member. If they accept, you become an administrator.</p>
      {transfer ? <><p>Ownership offer pending for {members.find(member => member.userId === transfer.toUserId)?.email ?? "a member"}.</p>
        <button className="button button-quiet" type="button" onClick={() => void cancelTransfer()}>Cancel ownership offer</button></> :
        <form className="account-form" onSubmit={event => { event.preventDefault(); const form = new FormData(event.currentTarget); void change("ownership-transfer", "POST", { userId: form.get("userId") }); }}>
          <p>Select a member from the current member page. Use the member page controls above to see more members.</p>
          <label>Member<select name="userId" required defaultValue=""><option value="" disabled>Select member</option>{members.filter(member => member.role !== "Owner").map(member => <option key={member.userId} value={member.userId}>{member.email}</option>)}</select></label>
          <button className="button button-quiet" type="submit">Offer ownership</button></form>}
    </>}
  </section>;
}

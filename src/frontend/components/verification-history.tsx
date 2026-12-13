"use client";
import { useState } from "react";
type Decision = { status: string; note: string; createdAtUtc: string; actorUserId?: string };
export function VerificationHistory({ requestId, admin = false }: { requestId: string; admin?: boolean }) {
  const [items, setItems] = useState<Decision[] | null>(null);
  const [message, setMessage] = useState("");
  async function load() {
    setMessage("Loading review history…");
    try {
      const prefix = admin ? "/api/v1/admin/verification-requests/" : "/api/v1/verification-requests/";
      const response = await fetch(prefix + requestId + "/history", { cache: "no-store" });
      if (!response.ok) throw new Error();
      setItems(await response.json() as Decision[]); setMessage("");
    } catch { setItems(null); setMessage("Unable to load review history."); }
  }
  return <section aria-label="Verification review history"><button type="button" className="button button-quiet" onClick={() => void load()}>{items ? "Refresh review history" : "View review history"}</button>
    <p role="status" aria-live="polite">{message}</p>{items && (items.length === 0 ? <p>No recorded review history.</p> : <ol>{items.map((item, index) =>
      <li key={item.status + item.createdAtUtc + index}><p>{item.status} · <time dateTime={item.createdAtUtc}>{new Date(item.createdAtUtc).toLocaleString()}</time></p>
        {item.actorUserId && <p>Reviewer: {item.actorUserId}</p>}<p className="profile-biography">{item.note}</p></li>)}</ol>)}
  </section>;
}

"use client";
import { useEffect, useState } from "react";
import Link from "next/link";
type Notice = { id: string; message: string; path: string; createdAtUtc: string; isRead: boolean };
type NoticePage = { items: Notice[]; page: number; pageSize: number; total: number };
export function NotificationList() {
  const [items, setItems] = useState<Notice[]>([]);
  const [message, setMessage] = useState("Loading notifications…");
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/notifications/page?page=" + page, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); const result = await response.json() as NoticePage; setItems(result.items); setTotal(result.total); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) setMessage("Sign in to view notifications."); });
    return () => controller.abort();
  }, [page]);
  async function markRead(id: string) {
    try {
      const response = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!response.ok) throw new Error();
      const csrf = await response.json() as { token: string };
      const result = await fetch("/api/v1/notifications/" + id + "/read", { method: "POST", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (!result.ok) throw new Error();
      setItems(current => current.map(item => item.id === id ? { ...item, isRead: true } : item)); setMessage("");
    } catch { setMessage("Unable to update the notification."); }
  }
  async function markAllRead() {
    try {
      const response = await fetch("/api/v1/auth/csrf", { cache: "no-store" });
      if (!response.ok) throw new Error();
      const csrf = await response.json() as { token: string };
      const result = await fetch("/api/v1/notifications/read-all", { method: "POST", headers: { "X-CSRF-TOKEN": csrf.token } });
      if (!result.ok) throw new Error();
      setItems(current => current.map(item => ({ ...item, isRead: true }))); setMessage("Notifications marked as read.");
    } catch { setMessage("Unable to mark notifications as read."); }
  }
  return <main className="account-page"><Link className="wordmark" href="/">Build<span>Link</span></Link>
    <section className="account-panel"><p className="eyebrow">Your account</p><h1>Notifications</h1>
      {total > 0 && <button type="button" className="button button-quiet" onClick={() => void markAllRead()}>Mark all as read</button>}
      <p role="status" aria-live="polite">{message}</p>{!message && items.length === 0 && <p>No notifications yet.</p>}
      {items.map(item => <article key={item.id} className="discovery-result"><p><Link href={item.path}>{item.message}</Link></p>
        <p>{new Date(item.createdAtUtc).toLocaleString()} · {item.isRead ? "Read" : "Unread"}</p>
        {!item.isRead && <button type="button" className="button button-quiet" onClick={() => void markRead(item.id)}>Mark as read</button>}</article>)}
      <nav aria-label="Notification pages" className="pagination">{page > 1 && <button type="button" onClick={() => setPage(current => current - 1)}>Previous</button>}
        {page * 25 < total && <button type="button" onClick={() => setPage(current => current + 1)}>Next</button>}</nav>
    </section></main>;
}

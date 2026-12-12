"use client";
import { useEffect, useState } from "react";
import { AdminDeletionJournal } from "./admin-deletion-journal";

type Status = { pending: number; retried: number; oldestCreatedAtUtc: string | null; storageConfigured: boolean; pendingUploads: number; retriedUploads: number; unattributedUploads: number };
type Receipt = { requestId: string; createdAtUtc: string; filesScheduled: number; pending: number; retried: number; uploadsAssociated: number; uploadsPending: number; uploadsRetried: number };
type ReceiptPage = { items: Receipt[]; total: number; pageSize: number };

export function AdminStorageCleanup() {
  const [status, setStatus] = useState<Status | null>(null);
  const [message, setMessage] = useState("Loading cleanup status…");
  const [revision, setRevision] = useState(0);
  const [page, setPage] = useState(1);
  const [receipts, setReceipts] = useState<ReceiptPage | null>(null);
  const [receiptMessage, setReceiptMessage] = useState("Loading deletion cleanup records…");
  useEffect(() => {
    const controller = new AbortController();
    fetch("/api/v1/admin/storage-cleanup", { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setStatus(await response.json() as Status); setMessage(""); })
      .catch(() => { if (!controller.signal.aborted) { setStatus(null); setMessage("Unable to load cleanup status."); } });
    return () => controller.abort();
  }, [revision]);
  useEffect(() => {
    const controller = new AbortController();
    fetch(`/api/v1/admin/deletion-cleanup/page?page=${page}`, { cache: "no-store", signal: controller.signal })
      .then(async response => { if (!response.ok) throw new Error(); setReceipts(await response.json() as ReceiptPage); setReceiptMessage(""); })
      .catch(() => { if (!controller.signal.aborted) { setReceipts(null); setReceiptMessage("Unable to load deletion cleanup records."); } });
    return () => controller.abort();
  }, [page, revision]);
  return <section><h2>File cleanup</h2>
    <p>These totals cover all queued file removals. They do not confirm that a particular account has been fully erased.</p>
    <button type="button" className="button button-quiet" onClick={() => setRevision(value => value + 1)}>Refresh cleanup status</button>
    <p role="status" aria-live="polite">{message}</p>
    {status && <><p>Waiting for removal: {status.pending} · Items with failed attempts: {status.retried}</p>
      <p>Object storage configured: {status.storageConfigured ? "Yes" : "No"}</p>
      <p>Uploads being finalized or awaiting cleanup: {status.pendingUploads} · Upload cleanup items with failed attempts: {status.retriedUploads}</p>
      <p>Older uploads without an identified owner or deletion request: {status.unattributedUploads}</p>
      {status.oldestCreatedAtUtc && <p>Oldest queued removal: {new Date(status.oldestCreatedAtUtc).toLocaleString()}</p>}</>}
    <h3>Account deletion cleanup records</h3><p>These records track files queued during account removal and linked abandoned uploads. A cleared queue does not confirm deletion of backups, object versions or files that were never queued.</p>
    <p role="status" aria-live="polite">{receiptMessage}</p>
    {receipts && <>{receipts.items.length === 0 && <p>No cleanup records on this page.</p>}
      {receipts.items.map(receipt => <article className="discovery-result" key={receipt.requestId}>
        <p>Request: {receipt.requestId}</p><p>Account removed: {new Date(receipt.createdAtUtc).toLocaleString()}</p>
        <p>Files queued: {receipt.filesScheduled} · Waiting: {receipt.pending} · Items with failed attempts: {receipt.retried}</p>
        <p>Abandoned uploads linked: {receipt.uploadsAssociated} · Waiting: {receipt.uploadsPending} · Items with failed attempts: {receipt.uploadsRetried}</p>
      </article>)}
      <nav aria-label="Deletion cleanup record pages"><button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button> <span>Page {page} · {receipts.total} records</span> <button type="button" disabled={page * receipts.pageSize >= receipts.total} onClick={() => setPage(value => value + 1)}>Next</button></nav>
    </>}
    <AdminDeletionJournal />
  </section>;
}

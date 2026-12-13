# Draft retention and deletion schedule

This is a proposed operating schedule for review before production. It is not legal advice or a statement of compliance. The service owner must approve a final schedule, lawful basis, exceptions and holds before any automated purge is enabled.

| Data | Proposed period | Proposed action and limits |
| --- | --- | --- |
| Rejected or revoked verification evidence | 90 days after the final rejection or revocation | An authorized administrator reviews the record and queues evidence removal. Preserve decision history separately. Approved evidence is retained while approval is active; review its necessity every 12 months. |
| Audit events | 365 days after the event | Review and delete or aggregate according to the approved security and legal policy. Audit text can contain identifiers; do not describe it as anonymous. |
| Closed shared enquiries | 2 years after closure | Review for deletion or minimization, subject to any unresolved dispute or hold. Sender and recipient data require separate consideration. |
| Closed or withdrawn job applications | 2 years after final status or withdrawal | Review for deletion or minimization, subject to an applicable hold and the employer's obligations. |
| Database and storage backups | 35 days | Expire backup sets through the backup provider; deletion from the live system does not erase existing backups. Document any longer immutable retention, replication and recovery exceptions. |
| Abandoned uploads | As soon as the cleanup worker can safely obtain the upload lock | Retry failures and alert an operator. Pre-owner-tracking intents cannot reliably be attributed to an individual deletion request and need separate inventory and cleanup. |

Do not discard data under an active legal, security, fraud or dispute hold. A deletion request may require different treatment from these proposed ordinary schedules. Before enabling account deletion, verify live-key cleanup, all object versions and replicas, and how backup restores reapply deletions. Keep the limited account-deletion feature disabled until the approved policy and these processes are in place.

Administrators can queue evidence removal from rejected or revoked verification requests with an audit reason and place or release a version-checked hold on verification requests. A verification hold blocks new evidence removal and blocks limited deletion of the submitter's account while the hold is active. Holds cannot recall removals already queued; check the cleanup queue before placing one. If an operator explicitly sets both `VerificationRetention__Enabled=true` and `VerificationRetention__Days` to a reviewed value from 1 to 36500, the hourly worker queues evidence from unheld rejected or revoked requests after the configured interval. It preserves the request and decision history, records an audit event and relies on the durable storage cleanup worker. The default is disabled, with no default retention period. This hold applies only to verification requests; it is not a general legal hold across other records, backups or replicas.

Administrators can also place and release version-checked holds on individual applications, enquiries and audit events with a reason recorded in the audit log. Holds on shared records block limited account deletion when it would alter the record or its status history. Independently configured hourly workers can delete unheld terminal applications, closed enquiries and audit events after their configured periods. They are disabled by default and each needs an explicit period of 1 to 36500 days. Applications and enquiries without a recorded final-status date are preserved. These are individual-record holds, not a general case-wide legal hold; they do not cover backups, replicas or other record types.

The application provides a separately configured signed journal and a reviewed replay workflow after restoration; it does not remove replicas or backups automatically. Approval of this draft cannot be inferred from its presence in the repository.

## Backup and restore handling

Before enabling deletion, the operator must inventory every database backup, object-store backup, versioned replica and immutable copy; document its location, encryption, access controls, hold rules, expiry and owner. Retire copies according to the approved schedule and retain evidence of expiry from each provider. Do not promise that a live deletion immediately removes an immutable backup.

Restoring an older backup can restore deleted records or files. Maintain a protected, independently durable deletion journal outside the restored data set, with the minimum identifiers necessary to reapply removals. Restrict access, set its own retention and approval rules, and preserve hold decisions. Restore into an isolated environment, reconcile every deletion after the backup timestamp against that journal, remove corresponding live data and tracked object versions, and verify before bringing the restored system online. The application can record and prepare replay of tracked committed deletions; the operator must still investigate unresolved entries and account for objects, holds, backups and replicas not represented by the journal. Validate the recovery procedure in the intended environment.

For rejected or revoked verification requests, administrators may explicitly remove a registration number with a reason and confirmation after review. Request and account holds block this action. This does not remove numbers appearing in evidence, notes, audit records or backups, and does not establish a retention period or legal approval. Evidence-removal controls remain separate and disabled scheduled retention still requires a reviewed period.

## Legacy upload intents

The cleanup worker retries orphaned intents using their storage keys and respects upload locks. An administrator can monitor the number that have neither an owner nor a deletion request in the cleanup screen. Historical ownerless intents cannot safely be assigned to a particular person without independent evidence; do not invent a link. Investigate repeated failures, confirm whether the underlying object and all versions have been removed, and document unresolved keys separately from account-specific completion receipts.

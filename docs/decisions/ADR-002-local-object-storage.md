# ADR-002: Local S3-compatible storage

**Status:** Accepted for local development

The previously configured MinIO container images were unavailable when pulled. The upstream community project now documents source-only distribution. Local Compose uses the Silo S3-compatible server and its bundled client instead, preserving the private-bucket S3 abstraction and local data volume. This is a local-development substitution; production storage must be selected, secured, backed up and reviewed separately.

Reference: https://github.com/minio/minio and https://github.com/pgsty/silo

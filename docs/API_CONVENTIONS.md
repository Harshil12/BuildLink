# API conventions

Public API endpoints are versioned below `/api/v1`. JSON uses camelCase DTOs; persistence entities never cross the API boundary. Collection responses include items and pagination metadata. Validation and operational errors use RFC 7807 Problem Details. Mutation endpoints require authentication, authorization and cancellation support.

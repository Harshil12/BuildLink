/** User-facing messages based on HTTP status, without exposing server diagnostics. */
export function actionError(status: number, fallback: string): string {
  if (status === 400 || status === 422) return "Some details are invalid. Check the fields and try again.";
  if (status === 401) return "Your session has expired. Sign in and try again.";
  if (status === 403) return "You do not have permission to make this change.";
  if (status === 404) return "This item is no longer available. Refresh and try again.";
  if (status === 409) return "This item changed or the action is blocked. Refresh and try again.";
  if (status === 429) return "Too many requests. Please wait and try again.";
  if (status >= 500) return "The service is temporarily unavailable. Please try again.";
  return fallback;
}

"use client";

import type { ReactNode } from "react";
import { clearValidation, validateRequiredText } from "../lib/form-validation";

// Native required validation accepts whitespace-only text; the API does not.
export function FormValidationBoundary({ children }: { children: ReactNode }) {
  return <div onInputCapture={event => {
    if (event.target instanceof HTMLElement) { const form = event.target.closest("form"); if (form) clearValidation(form); }
  }} onSubmitCapture={event => {
    if (event.target instanceof HTMLFormElement && !validateRequiredText(event.target)) { event.preventDefault(); event.stopPropagation(); }
  }}>{children}</div>;
}

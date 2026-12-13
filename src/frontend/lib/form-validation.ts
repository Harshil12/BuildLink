import type { FormEvent } from "react";

type Field = HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement;

function fail(field: Field, message: string): false {
  field.setCustomValidity(message);
  field.reportValidity();
  field.focus();
  return false;
}

/** Clear cross-field errors when the user edits either side of a comparison. */
export function clearValidation(form: HTMLFormElement) {
  for (const field of form.querySelectorAll<HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement>("input, textarea, select")) field.setCustomValidity("");
}
export function clearFormValidation(event: FormEvent<HTMLFormElement>) { clearValidation(event.currentTarget); }

export function validateRequiredText(form: HTMLFormElement): boolean {
  for (const field of form.querySelectorAll<HTMLInputElement | HTMLTextAreaElement>("input[required], textarea[required]")) {
    if (field.disabled || field instanceof HTMLInputElement && ["password", "file", "checkbox", "radio", "number", "date"].includes(field.type)) continue;
    if (!field.value.trim()) return fail(field, "Enter a value containing more than spaces.");
  }
  return true;
}

export function validatePassword(form: HTMLFormElement, name: string): boolean {
  const field = form.elements.namedItem(name);
  if (!(field instanceof HTMLInputElement)) return false;
  if (field.value.length < 12 || !/[A-Z]/.test(field.value) || !/[a-z]/.test(field.value) || !/[0-9]/.test(field.value) || !/[^a-zA-Z0-9]/.test(field.value))
    return fail(field, "Use at least 12 characters with uppercase, lowercase, a number and a symbol.");
  return true;
}

export function validateRange(form: HTMLFormElement, minName: string, maxName: string, label: string): boolean {
  const min = form.elements.namedItem(minName), max = form.elements.namedItem(maxName);
  if (!(min instanceof HTMLInputElement) || !(max instanceof HTMLInputElement)) return false;
  if (min.value !== "" && max.value !== "" && Number(min.value) > Number(max.value)) return fail(max, `${label} must be greater than or equal to the minimum.`);
  return true;
}

export function validatePhone(form: HTMLFormElement, name: string): boolean {
  const field = form.elements.namedItem(name);
  if (!(field instanceof HTMLInputElement) || !field.value.trim()) return true;
  if (!/^[0-9+() -]+$/.test(field.value) || (field.value.match(/[0-9]/g) ?? []).length < 7) return fail(field, "Enter at least 7 digits using only numbers, spaces, +, -, and parentheses.");
  return true;
}

export function validateUploadSize(form: HTMLFormElement, name: string, minimumBytes = 1): boolean {
  const field = form.elements.namedItem(name);
  if (!(field instanceof HTMLInputElement) || !field.files?.length) return true;
  const file = field.files[0];
  if (file.size < minimumBytes || file.size > 5_000_000) return fail(field, "Choose a non-empty file no larger than 5 MB.");
  return true;
}

export function validateHttpUrl(form: HTMLFormElement, name: string): boolean {
  const field = form.elements.namedItem(name);
  if (!(field instanceof HTMLInputElement) || !field.value.trim()) return true;
  try { const url = new URL(field.value.trim()); if (url.protocol === "http:" || url.protocol === "https:") return true; } catch { /* Show the same guidance for invalid URLs. */ }
  return fail(field, "Enter a website starting with http:// or https://.");
}

"use client";

import { useEffect, useRef, type ReactNode } from "react";
import { SlidersHorizontal } from "lucide-react";
import { clearValidation, validateRange } from "../lib/form-validation";

export function DiscoveryFilters({ children, hasFilters }: { children: ReactNode; hasFilters: boolean }) {
  const details = useRef<HTMLDetailsElement>(null);
  useEffect(() => {
    if (details.current) details.current.open = !window.matchMedia("(max-width: 600px)").matches || hasFilters;
  }, [hasFilters]);
  return <details ref={details} className="discovery-filters" open onInput={event => {
    if (event.target instanceof HTMLElement) { const form = event.target.closest("form"); if (form) clearValidation(form); }
  }} onSubmitCapture={event => {
    if (event.target instanceof HTMLFormElement && event.target.elements.namedItem("minExperience") && !validateRange(event.target, "minExperience", "maxExperience", "Maximum experience")) event.preventDefault();
  }}>
    <summary><SlidersHorizontal size={18} aria-hidden="true" /><span>Search and filters</span>{hasFilters && <span className="filter-indicator">Active</span>}</summary>
    {children}
  </details>;
}

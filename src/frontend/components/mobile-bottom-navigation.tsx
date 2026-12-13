"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { BriefcaseBusiness, Building2, Home, Search, UserRound } from "lucide-react";

const items = [
  { href: "/", label: "Home", Icon: Home },
  { href: "/professionals", label: "Discover", Icon: Search },
  { href: "/companies", label: "Companies", Icon: Building2 },
  { href: "/jobs", label: "Jobs", Icon: BriefcaseBusiness },
  { href: "/account", label: "Account", Icon: UserRound },
];

export function MobileBottomNavigation() {
  const pathname = usePathname();
  return <nav className="mobile-bottom-nav" aria-label="Mobile navigation">
    {items.map(({ href, label, Icon }) => {
      const active = href === "/" ? pathname === "/" : pathname === href || pathname.startsWith(href + "/") ||
        (href === "/account" && ["/login", "/register", "/forgot-password", "/reset-password"].includes(pathname));
      return <Link key={href} href={href} aria-current={active ? "page" : undefined}>
        <span className="mobile-nav-icon"><Icon size={21} strokeWidth={active ? 2.2 : 1.8} aria-hidden="true" /></span>
        <span>{label}</span>
      </Link>;
    })}
  </nav>;
}

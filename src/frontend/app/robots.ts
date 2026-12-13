import type { MetadataRoute } from "next";
import { siteOrigin } from "../lib/site";
export default function robots(): MetadataRoute.Robots {
  const origin = siteOrigin();
  return { rules: { userAgent: "*", allow: "/", disallow: ["/account/", "/admin", "/login", "/register", "/verify-email", "/forgot-password", "/reset-password", "/privacy", "/terms"] },
    ...(origin ? { sitemap: origin + "/sitemap.xml" } : {}) };
}

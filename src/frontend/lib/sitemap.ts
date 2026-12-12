export type SitemapPage = { items: string[]; page: number; pageSize: number; total: number };
export const sitemapResources = ["professionals", "companies", "jobs"] as const;
export type SitemapResource = typeof sitemapResources[number];
export function escapeXml(value: string): string {
  return value.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;").replace(/'/g, "&apos;");
}
export async function loadSitemapPage(resource: SitemapResource, page: number): Promise<SitemapPage> {
  const api = process.env.API_ORIGIN ?? "http://localhost:8080";
  const response = await fetch(api + "/api/v1/discovery/sitemap/" + resource + "?page=" + page, { cache: "no-store" });
  if (!response.ok) throw new Error("Sitemap source unavailable");
  return await response.json() as SitemapPage;
}

import { siteOrigin } from "../../../../lib/site";
import { escapeXml, loadSitemapPage, sitemapResources, type SitemapResource } from "../../../../lib/sitemap";
export const dynamic = "force-dynamic";
export async function GET(_request: Request, { params }: { params: Promise<{ resource: string; page: string }> }) {
  const origin = siteOrigin();
  if (!origin) return new Response("SITE_URL is not configured", { status: 503 });
  const { resource, page: pageText } = await params;
  if (!/^[1-9]\d{0,4}$/.test(pageText)) return new Response("Not found", { status: 404 });
  const page = Number(pageText);
  if (page > 50000 || (resource === "static" && page !== 1) || (resource !== "static" && !sitemapResources.includes(resource as SitemapResource))) return new Response("Not found", { status: 404 });
  try {
    const paths = resource === "static" ? ["", "/about", "/faq", "/contact", "/professionals", "/companies", "/jobs"] :
      (await loadSitemapPage(resource as SitemapResource, page)).items.map(slug => "/" + resource + "/" + encodeURIComponent(slug));
    const body = '<?xml version="1.0" encoding="UTF-8"?><urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">' +
      paths.map(path => "<url><loc>" + escapeXml(origin + path) + "</loc></url>").join("") + "</urlset>";
    return new Response(body, { headers: { "Content-Type": "application/xml; charset=utf-8", "Cache-Control": "no-store" } });
  } catch { return new Response("Sitemap source unavailable", { status: 503 }); }
}

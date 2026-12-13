import { siteOrigin } from "../../lib/site";
import { escapeXml, loadSitemapPage, sitemapResources } from "../../lib/sitemap";
export const dynamic = "force-dynamic";
export async function GET() {
  const origin = siteOrigin();
  if (!origin) return new Response("SITE_URL is not configured", { status: 503 });
  try {
    const pages = await Promise.all(sitemapResources.map(resource => loadSitemapPage(resource, 1)));
    const counts = pages.map(item => Math.ceil(item.total / item.pageSize));
    if (counts.some(count => !Number.isSafeInteger(count) || count < 0 || count > 50000) || 1 + counts.reduce((sum, count) => sum + count, 0) > 50000)
      throw new Error("Sitemap index limit exceeded");
    const indexes = [origin + "/sitemaps/static/1"];
    sitemapResources.forEach((resource, index) => {
      const count = counts[index];
      for (let page = 1; page <= count; page++) indexes.push(origin + "/sitemaps/" + resource + "/" + page);
    });
    const body = '<?xml version="1.0" encoding="UTF-8"?><sitemapindex xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">' +
      indexes.map(url => "<sitemap><loc>" + escapeXml(url) + "</loc></sitemap>").join("") + "</sitemapindex>";
    return new Response(body, { headers: { "Content-Type": "application/xml; charset=utf-8", "Cache-Control": "no-store" } });
  } catch { return new Response("Sitemap source unavailable", { status: 503 }); }
}

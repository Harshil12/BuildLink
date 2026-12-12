import { afterEach, describe, expect, it, vi } from "vitest";
import { GET as index } from "../app/sitemap.xml/route";
import { GET as page } from "../app/sitemaps/[resource]/[page]/route";

afterEach(() => { vi.unstubAllGlobals(); vi.unstubAllEnvs(); });

describe("sitemap routes", () => {
  it("returns an error instead of a partial index when a source fails", async () => {
    vi.stubEnv("SITE_URL", "https://buildlink.example");
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response("unavailable", { status: 503 })));
    expect((await index()).status).toBe(503);
  });

  it("indexes all bounded pages and escapes public slugs", async () => {
    vi.stubEnv("SITE_URL", "https://buildlink.example");
    const fetchMock = vi.fn().mockImplementation(async (url: string) => {
      const count = url.includes("professionals") ? 1001 : 0;
      return new Response(JSON.stringify({ items: ["hello&world"], page: 1, pageSize: 1000, total: count }), { status: 200 });
    });
    vi.stubGlobal("fetch", fetchMock);
    const response = await index();
    const xml = await response.text();
    expect(response.status).toBe(200);
    expect(xml).toContain("https://buildlink.example/sitemaps/professionals/1");
    expect(xml).toContain("https://buildlink.example/sitemaps/professionals/2");
    const listing = await page(new Request("https://buildlink.example/sitemaps/professionals/1"), { params: Promise.resolve({ resource: "professionals", page: "1" }) });
    expect(await listing.text()).toContain("https://buildlink.example/professionals/hello%26world");
  });

  it("rejects invalid page identifiers before requesting the API", async () => {
    vi.stubEnv("SITE_URL", "https://buildlink.example");
    const fetchMock = vi.fn(); vi.stubGlobal("fetch", fetchMock);
    const response = await page(new Request("https://buildlink.example/sitemaps/jobs/0"), { params: Promise.resolve({ resource: "jobs", page: "0" }) });
    expect(response.status).toBe(404);
    expect(fetchMock).not.toHaveBeenCalled();
  });
});

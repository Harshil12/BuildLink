import { afterEach, describe, expect, it, vi } from "vitest";
import { escapeXml, loadSitemapPage } from "./sitemap";

afterEach(() => { vi.unstubAllGlobals(); vi.unstubAllEnvs(); });

describe("sitemap generation", () => {
  it("escapes characters that would otherwise change XML structure", () => {
    expect(escapeXml(`https://example.test/?q=<x>&name="A's"`))
      .toBe("https://example.test/?q=&lt;x&gt;&amp;name=&quot;A&apos;s&quot;");
  });

  it("requests the selected bounded source page", async () => {
    vi.stubEnv("API_ORIGIN", "http://api.test");
    const page = { items: ["profile-one"], page: 3, pageSize: 1000, total: 3000 };
    const fetchMock = vi.fn().mockResolvedValue(new Response(JSON.stringify(page), { status: 200 }));
    vi.stubGlobal("fetch", fetchMock);
    await expect(loadSitemapPage("professionals", 3)).resolves.toEqual(page);
    expect(fetchMock).toHaveBeenCalledWith("http://api.test/api/v1/discovery/sitemap/professionals?page=3", { cache: "no-store" });
  });

  it("does not treat a failed source as an empty sitemap", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response("unavailable", { status: 503 })));
    await expect(loadSitemapPage("jobs", 1)).rejects.toThrow("Sitemap source unavailable");
  });
});

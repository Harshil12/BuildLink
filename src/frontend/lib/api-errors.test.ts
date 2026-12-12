import { describe, expect, it } from "vitest";
import { actionError } from "./api-errors";

describe("actionError", () => {
  it("provides actionable messages for common API failures", () => {
    expect(actionError(400, "fallback")).toMatch(/invalid/i);
    expect(actionError(401, "fallback")).toMatch(/sign in/i);
    expect(actionError(403, "fallback")).toMatch(/permission/i);
    expect(actionError(409, "fallback")).toMatch(/refresh/i);
    expect(actionError(413, "fallback")).toMatch(/large/i);
    expect(actionError(415, "fallback")).toMatch(/file type/i);
    expect(actionError(429, "fallback")).toMatch(/wait/i);
    expect(actionError(503, "fallback")).toMatch(/unavailable/i);
    expect(actionError(418, "fallback")).toBe("fallback");
  });
});

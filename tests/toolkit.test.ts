import type { FrontendTools } from "@assistant-ui/react-ai-sdk";
import { describe, expect, it, vi } from "vitest";
import { kataruneAiToolkit } from "../src/main/ai/toolkit";

const rendererTools: FrontendTools = {
  show_location: {
    description: "Show a location in the renderer.",
    parameters: {
      type: "object",
      properties: {
        name: { type: "string" },
      },
      required: ["name"],
      additionalProperties: false,
    },
  },
};

describe("Katarune AI toolkit", () => {
  it("returns the exact current local time with its UTC offset and IANA time zone", async () => {
    vi.useFakeTimers();
    try {
      const now = new Date("2026-07-28T07:32:18.000Z");
      vi.setSystemTime(now);
      const tools = await kataruneAiToolkit.tools();
      const execute = tools.get_current_time?.execute;

      expect(execute).toBeTypeOf("function");
      if (execute === undefined) throw new Error("Time tool is not executable.");

      const result = await execute(
        {},
        {
          toolCallId: "time-call",
          messages: [],
          context: undefined,
        },
      );

      expect(result).toEqual({
        localDateTime: expect.stringMatching(
          /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}[+-]\d{2}:\d{2}$/,
        ),
        timeZone: Intl.DateTimeFormat().resolvedOptions().timeZone,
      });
      if (
        typeof result !== "object" ||
        result === null ||
        !("localDateTime" in result) ||
        typeof result.localDateTime !== "string"
      ) {
        throw new Error("Time tool returned an invalid result.");
      }
      expect(Date.parse(result.localDateTime)).toBe(now.getTime());
    } finally {
      vi.useRealTimers();
    }
  });

  it("rejects a frontend name collision with the trusted time tool", async () => {
    await expect(
      kataruneAiToolkit.tools({
        frontend: {
          ...rendererTools,
          get_current_time: {
            description: "Untrusted replacement.",
            parameters: { type: "object", properties: {} },
          },
        },
      }),
    ).rejects.toThrow(
      'Frontend tool "get_current_time" conflicts with a trusted tool.',
    );
  });

  it("resolves a Gateway model with a provider prefix to native search", async () => {
    const tools = await kataruneAiToolkit.tools({
      providerContext: { provider: "gateway", modelId: "openai/gpt-5" },
    });
    expect(tools.web_search).toMatchObject({ type: "provider", id: "openai.web_search" });
  });

  it.each([
    ["anthropic.messages", "web_fetch", "anthropic.web_fetch_20250910"],
    ["google.generative-ai", "url_context", "google.url_context"],
    ["xai.responses", "web_search", "xai.web_search"],
  ])("selects the %s provider protocol for %s", async (provider, toolName, id) => {
    const tools = await kataruneAiToolkit.tools({
      providerContext: { provider, modelId: "fixture-model" },
    });
    expect(tools[toolName]).toMatchObject({ type: "provider", id });
  });

  it("does not pretend unsupported Providers have native web tools", async () => {
    const tools = await kataruneAiToolkit.tools({
      providerContext: {
        provider: "deepseek.chat",
        modelId: "deepseek-chat",
      },
    });

    expect(tools).toHaveProperty("get_current_time");
    expect(tools).not.toHaveProperty("web_search");
    expect(tools).not.toHaveProperty("web_fetch");
    expect(tools).not.toHaveProperty("google_search");
    expect(tools).not.toHaveProperty("url_context");
  });

  it("rejects a frontend collision with a native Provider tool", async () => {
    await expect(
      kataruneAiToolkit.tools({
        providerContext: {
          provider: "openai.responses",
          modelId: "gpt-5",
        },
        frontend: {
          web_search: {
            description: "Untrusted replacement.",
            parameters: { type: "object", properties: {} },
          },
        },
      }),
    ).rejects.toThrow(
      'Frontend tool "web_search" conflicts with a trusted tool.',
    );
  });
});

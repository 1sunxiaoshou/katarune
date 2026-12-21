import { afterEach, describe, expect, it, vi } from "vitest";
import { KataruneAttachmentAdapter, PickedAttachment } from "../src/renderer/src/chat/KataruneAttachmentAdapter";
import type { Asset, KataruneApi } from "../src/shared/ipc";

const assetId = "11111111-1111-4111-8111-111111111111";
const characterId = "22222222-2222-4222-8222-222222222222";

afterEach(() => {
  vi.unstubAllGlobals();
});

function readyAttachment(overrides: Partial<Asset> = {}): Asset {
  return {
    id: assetId,
    kind: "chat_attachment",
    status: "ready",
    mimeType: "application/octet-stream",
    byteSize: 3,
    sha256: "a".repeat(64),
    originalName: "数据.dat",
    createdAt: new Date(),
    updatedAt: new Date(),
    ...overrides,
  } as Asset;
}

describe("KataruneAttachmentAdapter", () => {
  it("references a picked file using its disk size without reading a placeholder blob", async () => {
    const reference = vi.fn(async () => readyAttachment());
    const file = new PickedAttachment({ name: "数据.dat", type: "application/octet-stream", size: 3, reference });
    const adapter = new KataruneAttachmentAdapter(characterId);
    const pending = await adapter.add({ file });
    expect(reference).toHaveBeenCalledWith(characterId);
    expect(pending.file?.size).toBe(3);
    expect((await adapter.send(pending)).content[0]?.data).toBe(`katarune-asset://asset/${assetId}`);
  });

  it("passes the File to preload and sends only an asset URL", async () => {
    const importLocalChatAttachment = vi.fn(async () => readyAttachment());
    const releaseChatAttachment = vi.fn(async () => ({ success: true as const }));
    vi.stubGlobal("window", {
      katarune: {
        importLocalChatAttachment,
        releaseChatAttachment,
      } as unknown as KataruneApi,
    });
    const adapter = new KataruneAttachmentAdapter(characterId);
    const file = new File([new Uint8Array([1, 2, 3])], "数据.dat");

    const pending = await adapter.add({ file });
    expect(importLocalChatAttachment).toHaveBeenCalledWith(characterId, file);

    const complete = await adapter.send(pending);
    expect(complete.content).toEqual([
      {
        type: "file",
        mimeType: "application/octet-stream",
        filename: "数据.dat",
        data: `katarune-asset://asset/${assetId}`,
      },
    ]);
    expect(JSON.stringify(complete)).not.toContain("data:");
  });

  it("releases a removed draft while main remains responsible for reference checks", async () => {
    const releaseChatAttachment = vi.fn(async () => ({ success: true as const }));
    vi.stubGlobal("window", {
      katarune: {
        importLocalChatAttachment: vi.fn(async () =>
          readyAttachment({ mimeType: "image/png", originalName: "截图.png" }),
        ),
        releaseChatAttachment,
      } as unknown as KataruneApi,
    });
    const adapter = new KataruneAttachmentAdapter(characterId);
    const pending = await adapter.add({
      file: new File([new Uint8Array([1, 2, 3])], "截图.png", {
        type: "image/png",
      }),
    });

    expect(pending.type).toBe("image");
    expect(pending.content).toEqual([
      {
        type: "image",
        image: `katarune-asset://asset/${assetId}`,
      },
    ]);
    await adapter.remove(pending);
    expect(releaseChatAttachment).toHaveBeenCalledWith({ assetId });
  });

  it("enforces the per-file limit before invoking main", async () => {
    const importLocalChatAttachment = vi.fn();
    vi.stubGlobal("window", {
      katarune: { importLocalChatAttachment } as unknown as KataruneApi,
    });
    const adapter = new KataruneAttachmentAdapter(characterId);
    const oversized = new File(
      [new Uint8Array(25 * 1024 * 1024 + 1)],
      "oversized.bin",
    );

    await expect(adapter.add({ file: oversized })).rejects.toThrow("25 MiB");
    expect(importLocalChatAttachment).not.toHaveBeenCalled();
  });
});

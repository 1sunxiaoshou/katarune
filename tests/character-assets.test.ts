import { mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, describe, expect, it } from "vitest";
import {
  copyAndHashFile,
  extractPackage,
  hashFile,
  parseActionPackManifest,
  parsePackageManifest,
} from "../src/main/characters/packageArchive";
import {
  assembleCharacterRuntimePackage,
  disambiguateActionKey,
  withSharedActions,
} from "../src/main/characters/runtimeCharacterPackage";
import { readVrmMetadata } from "../src/main/characters/vrmMetadata";
import { writePackageZip } from "../src/main/characters/zipWriter";

function buildGlb(doc: Record<string, unknown>, binPayload?: Buffer): Buffer {
  const rawJson = Buffer.from(JSON.stringify(doc), "utf8");
  const jsonPad = (4 - (rawJson.length % 4)) % 4;
  const jsonChunk = Buffer.concat([rawJson, Buffer.alloc(jsonPad, 0x20)]);

  let binSection = Buffer.alloc(0);
  if (binPayload) {
    const binPad = (4 - (binPayload.length % 4)) % 4;
    const binChunk = Buffer.concat([binPayload, Buffer.alloc(binPad, 0x00)]);
    const binHeader = Buffer.alloc(8);
    binHeader.writeUInt32LE(binChunk.length, 0);
    binHeader.writeUInt32LE(0x004e4942, 4);
    binSection = Buffer.concat([binHeader, binChunk]);
  }

  const totalLength = 12 + 8 + jsonChunk.length + binSection.length;
  const header = Buffer.alloc(12);
  header.writeUInt32LE(0x46546c67, 0);
  header.writeUInt32LE(2, 4);
  header.writeUInt32LE(totalLength, 8);

  const jsonHeader = Buffer.alloc(8);
  jsonHeader.writeUInt32LE(jsonChunk.length, 0);
  jsonHeader.writeUInt32LE(0x4e4f534a, 4);

  return Buffer.concat([header, jsonHeader, jsonChunk, binSection]);
}

const tempDirs: string[] = [];
afterEach(async () => {
  await Promise.all(
    tempDirs.splice(0).map((dir) => rm(dir, { recursive: true, force: true })),
  );
});

describe("character asset runtime assembly and zip export", () => {
  it("keeps movement and author keys isolated and rejects an incomplete grant list", () => {
    const runtime = assembleCharacterRuntimePackage({
      characterId: "partner", modelId: "model", modelVersion: "1", modelPath: "model.vrm",
      idleBaseAction: null, mountedActions: [],
    });
    const actions = Array.from({ length: 257 }, (_, index) => ({
      id: "item-" + index, key: "jump", name: "跳跃", description: "",
      playback: { kind: "oneShot" as const, motion: "jump.vrma" }, resolvePath: (file: string) => file,
    }));
    const full = withSharedActions(runtime, actions.slice(0, 256));
    expect(full.aiWhitelist.actions).toHaveLength(256);
    expect(full.aiWhitelist.actions).not.toContain("jump");
    expect(() => withSharedActions(full, actions.slice(256))).toThrow(/上限/);
    expect(() => withSharedActions(full, [actions[0]!])).toThrow(/重复/);
    expect(withSharedActions({ ...full, aiWhitelist: runtime.aiWhitelist }, actions.slice(256)).actions).toHaveLength(257);
    expect(runtime.actions).toEqual([]);
  });

  it("disambiguates duplicate action keys deterministically and assembles mixed sources", () => {
    const used = new Set<string>();
    const firstKey = disambiguateActionKey("wave", "11111111-1111-4111-8111-111111111111", used);
    const secondKey = disambiguateActionKey("wave", "22222222-2222-4222-8222-222222222222", used);
    expect(firstKey).toBe("wave");
    expect(secondKey).not.toBe("wave");
    expect(secondKey).toMatch(/^[a-z0-9]+(?:-[a-z0-9]+)*$/);

    const runtime = assembleCharacterRuntimePackage({
      characterId: "char-1",
      modelId: "model-1",
      modelVersion: "1.2.0",
      modelPath: "/models/model.vrm",
      idleBaseAction: {
        id: "idle-id",
        key: "idle",
        name: "基础待机",
        description: "站立",
        playback: { kind: "loop", motion: "actions/idle/motion.bundle" },
        resolvePath: (file) => `/builtin/${file}`,
      },
      mountedActions: [
        {
          role: "idleVariation",
          action: {
            id: "var-id",
            key: "idle-var",
            name: "张望",
            description: "随机张望",
            playback: { kind: "oneShot", motion: "var.vrma" },
            resolvePath: (file) => `/managed/${file}`,
          },
        },
        {
          role: "active",
          action: {
            id: "wave-a",
            key: "wave",
            name: "招手 A",
            description: "左手招手",
            playback: { kind: "oneShot", layer: "upperBody", motion: "a.vrma" },
            resolvePath: (file) => `/builtin/${file}`,
          },
        },
        {
          role: "active",
          action: {
            id: "wave-b",
            key: "wave",
            name: "招手 B",
            description: "右手招手",
            playback: { kind: "oneShot", layer: "upperBody", motion: "b.vrma" },
            resolvePath: (file) => `/managed/${file}`,
          },
        },
      ],
    });

    expect(runtime.formatVersion).toBe(3);
    expect(runtime.id).toBe("model-1");
    expect(runtime.model).toBe("/models/model.vrm");
    expect(runtime.bindings).toEqual([]);
    expect(runtime.idle).toEqual({ base: "idle-id", variations: ["var-id"] });
    expect(runtime.actions.map((action) => action.key)).toEqual([
      "idle",
      "idle-var",
      "wave",
      expect.stringMatching(/^wave-/),
    ]);
    expect(runtime.actions[0]!.playback.motion).toBe("/builtin/actions/idle/motion.bundle");
    expect(runtime.actions[1]!.playback.motion).toBe("/managed/var.vrma");
    expect(runtime.actions[3]!.playback.motion).toBe("/managed/b.vrma");
  });

  it("writes streaming STORE and DEFLATE ZIP entries that extract cleanly", async () => {
    const dir = await mkdtemp(join(tmpdir(), "katarune-zip-writer-"));
    tempDirs.push(dir);
    const pngSource = join(dir, "portrait.png");
    const vrmSource = join(dir, "avatar.vrm");
    const pngBytes = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4]);
    const vrmBytes = Buffer.from("glTF-mock-model-data-".repeat(64));
    await writeFile(pngSource, pngBytes);
    await writeFile(vrmSource, vrmBytes);

    const zipPath = join(dir, "exported.zip");
    const stagingDir = join(dir, "staging");
    await writePackageZip(
      [
        { name: "manifest.json", data: JSON.stringify({ name: "导出测试" }) },
        { name: "avatar/portrait.png", filePath: pngSource },
        { name: "avatar/动作.vrm", filePath: vrmSource },
      ],
      zipPath,
      stagingDir,
    );

    const extractedDir = join(dir, "extracted");
    const files = await extractPackage(
      zipPath,
      extractedDir,
      new AbortController().signal,
      () => {},
    );
    expect(files).toEqual([
      "manifest.json",
      "avatar/portrait.png",
      "avatar/动作.vrm",
    ]);
    expect(JSON.parse(await readFile(join(extractedDir, "manifest.json"), "utf8"))).toEqual({
      name: "导出测试",
    });
    expect(await readFile(join(extractedDir, "avatar/portrait.png"))).toEqual(pngBytes);
    expect(await readFile(join(extractedDir, "avatar/动作.vrm"))).toEqual(vrmBytes);
  });

  it("rejects unsafe or duplicate paths in writePackageZip", async () => {
    const dir = await mkdtemp(join(tmpdir(), "katarune-zip-writer-err-"));
    tempDirs.push(dir);
    await expect(
      writePackageZip(
        [{ name: "../escape.txt", data: "bad" }],
        join(dir, "bad.zip"),
        join(dir, "staging"),
      ),
    ).rejects.toThrow(/非法/);
    await expect(
      writePackageZip(
        [
          { name: "a.txt", data: "1" },
          { name: "A.txt", data: "2" },
        ],
        join(dir, "dup.zip"),
        join(dir, "staging"),
      ),
    ).rejects.toThrow(/重复/);
  });

  it("parses VRM 1.0 metadata and embedded thumbnail while rejecting VRM 0.x", async () => {
    const dir = await mkdtemp(join(tmpdir(), "katarune-vrm-meta-"));
    tempDirs.push(dir);
    const pngStub = Buffer.from([
      137, 80, 78, 71, 13, 10, 26, 10,
      0, 0, 0, 13, 73, 72, 68, 82,
      0, 0, 0, 4, 0, 0, 0, 4, 8, 6, 0, 0, 0,
    ]);
    const vrm1Path = join(dir, "avatar.vrm");
    await writeFile(
      vrm1Path,
      buildGlb(
        {
          asset: { version: "2.0" },
          bufferViews: [{ buffer: 0, byteOffset: 0, byteLength: pngStub.length }],
          images: [{ bufferView: 0, mimeType: "image/png" }],
          extensionsUsed: ["VRMC_vrm"],
          extensions: {
            VRMC_vrm: {
              specVersion: "1.0",
              meta: {
                name: "天宫",
                version: "2.1",
                authors: ["创作者A", "创作者B"],
                licenseUrl: "https://example.com/vrm-license",
                thumbnailImage: 0,
              },
            },
          },
        },
        pngStub,
      ),
    );

    const parsed = await readVrmMetadata(vrm1Path);
    expect(parsed.name).toBe("天宫");
    expect(parsed.version).toBe("2.1.0");
    expect(parsed.author).toBe("创作者A, 创作者B");
    expect(parsed.license).toBe("https://example.com/vrm-license");
    expect(parsed.thumbnail?.mimeType).toBe("image/png");
    expect(parsed.thumbnail?.bytes).toEqual(pngStub);

    // Real bundled default VRM must pass VRM 1.0 identifier check.
    const bundled = await readVrmMetadata(
      join(process.cwd(), "resources/characters/default-package/avatar/model.vrm"),
    );
    expect(bundled.name.length).toBeGreaterThan(0);

    const vrm0Path = join(dir, "legacy.vrm");
    await writeFile(
      vrm0Path,
      buildGlb({
        asset: { version: "2.0" },
        extensions: { VRM: { meta: { title: "old" } } },
      }),
    );
    await expect(readVrmMetadata(vrm0Path)).rejects.toMatchObject({
      name: "OperationRejected",
      reasonCode: "unsupported-media",
      message: expect.stringMatching(/VRM 1\.0/),
    });
  });

  it("streams copyAndHashFile in a single pass with matching sha256 and bytes", async () => {
    const dir = await mkdtemp(join(tmpdir(), "katarune-copy-hash-"));
    tempDirs.push(dir);
    const source = join(dir, "source.vrm");
    const destination = join(dir, "dest.vrm");
    const payload = Buffer.from("vrm-stream-payload-".repeat(2048));
    await writeFile(source, payload);

    const signal = new AbortController().signal;
    const streamedHash = await copyAndHashFile(source, destination, signal);
    const directHash = await hashFile(source, signal);
    expect(streamedHash).toBe(directHash);
    expect(await readFile(destination)).toEqual(payload);
  });

  it("distinguishes action pack manifests from full character manifests", () => {
    const validPack = parseActionPackManifest(
      JSON.stringify({
        formatVersion: 3,
        kind: "actions",
        name: "双人舞包",
        version: "1.0.0",
        actions: [
          {
            key: "spin",
            name: "转圈",
            description: "原地转身",
            playback: { kind: "oneShot", motion: "spin.vrma" },
          },
        ],
      }),
    );
    expect(validPack.kind).toBe("actions");
    expect(() =>
      parsePackageManifest(
        JSON.stringify({
          formatVersion: 3,
          kind: "actions",
          name: "双人舞包",
          version: "1.0.0",
          actions: [
            {
              key: "spin",
              name: "转圈",
              description: "原地转身",
              playback: { kind: "oneShot", motion: "spin.vrma" },
            },
          ],
        }),
      ),
    ).toThrow(/动作包.*导入动作/);
    expect(() =>
      parseActionPackManifest(
        JSON.stringify({
          formatVersion: 3,
          name: "完整角色",
          version: "1.0.0",
          portrait: "portrait.png",
          model: "avatar.vrm",
          actions: [],
        }),
      ),
    ).toThrow(/完整角色包/);
  });
});

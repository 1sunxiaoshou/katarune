import { loadBodyLibrary } from "../src/main/characters/bodyLibrary";
import { spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { mkdtemp, rm, writeFile, readFile, readdir } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, describe, expect, it } from "vitest";
import {
  extractPackage,
  parsePackageManifest,
  readImageHeader,
  validateAudioFileHeader,
  validatePackageSrt,
  validateCameraGlb,
  validateVrmaFile,
  validateVrmaGlb,
} from "../src/main/characters/packageArchive";
import { actionPackManifestSchema, isPackagePath, packageAnimationFiles, packageAudioFiles, packageSubtitleFiles, packageCameraFiles, primaryPlaybackFile } from "../src/shared/characterPackages";
import { packageZip } from "./packageZip";

const manifest = {
  formatVersion: 4,
  name: "测试包",
  version: "1.0.0",
  portrait: "portrait.png",
  model: "avatar.vrm",
  actions: [],
};
const directories: string[] = [];
afterEach(async () => {
  await Promise.all(
    directories
      .splice(0)
      .map((path) => rm(path, { recursive: true, force: true })),
  );
});
async function extract(
  entries: Parameters<typeof packageZip>[0],
  signal = new AbortController().signal,
  progress = (_files: number) => {},
) {
  const directory = await mkdtemp(join(tmpdir(), "katarune-package-test-"));
  directories.push(directory);
  const archive = join(directory, "pack.zip"),
    target = join(directory, "stage");
  await writeFile(archive, packageZip(entries));
  return extractPackage(archive, target, signal, progress);
}
describe("character package import boundary", () => {
  it("accepts only bounded, declarative native options with unique keys and valid defaults", () => {
    const toggle = { type: "boolean", key: "eyeMask", name: "佩戴眼罩", default: true };
    const form = { type: "enum", key: "form", name: "衣装", default: "dark",
      choices: [{ value: "dark", name: "深色" }, { value: "light", name: "浅色" }] };
    const parse = (...options: unknown[]) => parsePackageManifest(JSON.stringify({
      ...manifest, model: "avatar.prefab.bundle", bodyType: "girl", options,
      native: { packageId: "7d3c2d60-759a-40a9-8cc5-d6c64eb29aa7", platform: "StandaloneWindows64", modelSha256: "a".repeat(64) },
    }));
    expect(parse(toggle, form).options).toEqual([toggle, form]);
    expect(() => parse(toggle, toggle)).toThrow();
    expect(() => parse({ ...toggle, default: "true" })).toThrow();
    expect(() => parse({ ...toggle, path: "Body" })).toThrow();
    expect(() => parse({ ...form, default: "other" })).toThrow();
    expect(() => parse({ ...form, choices: [form.choices[0], form.choices[0]] })).toThrow();
    expect(() => parsePackageManifest(JSON.stringify({ ...manifest, options: [toggle] }))).toThrow();
  });

  it("validates normalized air data independently of body type and rejects legacy cuts", async () => {
    const base = JSON.parse(await readFile("unity/KataruneAvatar/Assets/Katarune/Resources/OriginalMotion.json", "utf8"));
    const parse = (bodyType: string, motion: unknown) => parsePackageManifest(JSON.stringify({
      ...manifest, model: "avatar/model.prefab.bundle", bodyType,
      native: {
        packageId: "7d3c2d60-759a-40a9-8cc5-d6c64eb29aa7", platform: "StandaloneWindows64",
        modelSha256: "a".repeat(64), motion,
      },
    }));
    for (const type of ["girl", "loli", "lady"]) expect(() => parse(type, base)).not.toThrow();
    for (const key of ["girlCuts", "girlHandoffs", "sprintStartExitFrame", "blends", "marionetteFeet"])
      expect(() => parse("girl", { ...base, [key]: {} })).toThrow();
    expect(() => parse("girl", { ...base, air: { ...base.air, walkAfter: 1 } })).toThrow();
    expect(() => parse("girl", { ...base, air: { ...base.air, landingPhase: { run: -1, sprint: 0 } } })).toThrow();
    expect(() => parse("girl", { ...base, air: { ...base.air, leftJump: {
      run: [{ first: .1, end: .5 }, { first: .4, end: .9 }], walk: [],
    } } })).toThrow();
  });
  it("checks the documented v4 example against the same parser used for installation", async () => {
    const doc = await readFile("docs/角色包规范.md", "utf8");
    const example = doc.split("## 2. 清单格式")[1]?.split("```json")[1]?.split("```")[0];
    expect(parsePackageManifest(example ?? "").aiExpressions).toEqual(["smile"]);
  });
  it("returns only the current verified prefab digest for the archive check", async () => {
    const { preflight } = await import(new URL("../scripts/character-preflight.mjs", import.meta.url).href);
    const directory = await mkdtemp(join(tmpdir(), "character-digest-"));
    directories.push(directory);
    const model = join(directory, "model.prefab.bundle");
    const data = Buffer.from("UnityFS\0one");
    const sha256 = createHash("sha256").update(data).digest("hex");
    await writeFile(model, data);
    await writeFile(model + ".info.json", JSON.stringify({ sha256, channels: [], sources: [] }));
    const runtime = { model, actions: [], expressions: [], grants: { actions: [], expressions: [] } };
    expect(await preflight(runtime, [])).toMatchObject({ ok: true, modelSha256: sha256 });
    await writeFile(model, "UnityFS\0two");
    const stale = await preflight(runtime, []);
    expect(stale).toMatchObject({ ok: false, errors: [expect.stringContaining("模型与绑定检查数据不一致")] });
    expect(stale).not.toHaveProperty("modelSha256");
  });
  it("preflights a ZIP without a Player and reports missing files and unresolved expressions together", async () => {
    const { packGlb } = await import("./cameraGlbFixture.mjs");
    const model = packGlb({
      asset: { version: "2.0" }, nodes: [{ mesh: 0 }], meshes: [{ primitives: [{ targets: [{ POSITION: 0 }] }] }],
      extensions: { VRMC_vrm: { specVersion: "1.0", expressions: { custom: {
        Smile: { morphTargetBinds: [{ node: 0, index: 0, weight: 1 }] },
      } } } },
    });
    const directory = await mkdtemp(join(tmpdir(), "character-preflight-"));
    directories.push(directory);
    const zip = join(directory, "test.katarune-character");
    const check = async (broken: boolean) => {
      const config = { ...manifest, actions: [action("wave"), action("show", "performance")],
        aiExpressions: [], expressions: [{
          key: "smile", source: broken ? "Missing" : "Smile", name: "微笑", description: "仅手动",
        }] };
      await writeFile(zip, packageZip([
        { name: "manifest.json", data: JSON.stringify(config) },
        { name: "avatar.vrm", data: model },
        { name: "portrait.png", data: await readFile("resources/characters/default-package/avatar/thumbnail.png") },
        ...(broken ? [] : ["wave.vrma", "show.vrma"].map(name => ({ name, data: packGlb({ asset: { version: "2.0" } }) }))),
      ]));
      const result = spawnSync(process.execPath, ["scripts/dev-movement.mjs", "--check", zip, "--validate-only"],
        { encoding: "utf8", env: { ...process.env, KATARUNE_AVATAR_PLAYER: join(directory, "absent.exe") } });
      expect(result.status, result.stderr).toBe(broken ? 1 : 0);
      return JSON.parse(result.stdout);
    };
    const defaults = (await loadBodyLibrary("resources/characters/body-types")).profiles.get("girl")!;
    const inherited = defaults.actions.filter(action => action.interactive).map(action => action.key);
    expect(await check(false)).toMatchObject({ ok: true, bindings: [{ matched: true }],
      ai: { actions: ["wave", ...inherited], performances: ["show"], expressions: [] } });
    expect(await check(true)).toMatchObject({ ok: false, ai: null, errors: expect.arrayContaining([
      expect.stringContaining("wave.vrma"), expect.stringContaining("show.vrma"), expect.stringContaining("Missing"),
    ]) });
    expect(await readdir(directory)).toEqual(["test.katarune-character"]);
  });
  const action = (key: string, kind = "oneShot", extra = {}) => ({ key, name: key, description: "测试动作", playback: { kind, motion: `${key}.vrma`, ...extra } });
  it("uses one catalog for idle, bindings and actions, with stable keys independent of labels", () => {
    const pack = parsePackageManifest(JSON.stringify({ ...manifest,
      actions: [action("idle", "loop"), action("shift"), action("wave"), action("think", "loop", { enter: "enter.vrma", exit: "exit.vrma" })],
      idle: { base: "idle", variations: ["shift"] }, bindings: { greet: "wave", think: "think", nod: "wave" },
    }));
    expect(pack.bindings?.greet).toBe("wave");
    expect(packageAnimationFiles(pack)).toEqual(["idle.vrma", "shift.vrma", "wave.vrma", "think.vrma", "enter.vrma", "exit.vrma"]);
    expect(() => parsePackageManifest(JSON.stringify({ ...pack, actions: pack.actions.map(a => ({ ...a, name: "同名显示名称" })) }))).not.toThrow();
  });
  it("only opts into room movement through a calibrated independent body loop", () => {
    const walk = { action: "walk", metersPerSecond: 1.1 };
    const calibration = { height: 1.4, radius: 0.21, standingRootY: 0.027 };
    const body = { ...calibration, walk };
    const parse = (value: unknown, movement = action("walk", "loop")) => parsePackageManifest(JSON.stringify({
      ...manifest, body: value, idle: { base: "idle" },
      actions: [action("idle", "loop"), movement],
    }));
    expect(parse(undefined).body).toBeUndefined();
    expect(parse(calibration).body).toEqual(calibration);
    expect(parse(body).body).toEqual(body);
    for (const invalid of [
      { ...body, radius: 0.25, height: 0.5 },
      { ...body, standingRootY: 2.01 },
      { ...body, radius: -0.1 },
      { ...body, walk: { ...walk, action: "missing" } },
      { ...body, walk: { ...walk, action: "idle" } },
      { ...body, walk: { ...walk, metersPerSecond: 0 } },
      { ...body, walk: { ...walk, metersPerSecond: 3.1 } },
      { ...body, script: "unknown" },
    ]) expect(() => parse(invalid)).toThrow();
    for (const movement of [
      action("walk"), action("walk", "performance"), action("walk", "loop", { layer: "upperBody" }),
      action("walk", "loop", { enter: "start.vrma" }), action("walk", "loop", { exit: "stop.vrma" }),
    ]) expect(() => parse(body, movement)).toThrow();
  });
  it("validates grounding, distinct movement loops and stride distances", () => {
    const stride = { cycleMeters: 1.26 };
    const walk = { action: "walk", metersPerSecond: 1.1, stride };
    const run = { action: "run", metersPerSecond: 4, stride };
    const pose = { action: "wave", left: 1, right: 0.2 };
    const grounding = { ankleHeight: 0.1,
      maxPelvisOffset: 0.09, poses: [pose] };
    const body = { standingRootY: 0.027, height: 1.4, radius: 0.21, walk, gaits: [run], grounding };
    const parse = (change: Record<string, unknown>) => parsePackageManifest(JSON.stringify({
      ...manifest, body: { ...body, ...change }, idle: { base: "idle" },
      actions: [action("idle", "loop"), action("walk", "loop"), action("run", "loop"),
        action("wave"), action("nod", "oneShot", { layer: "head" }), action("show", "performance")],
    }));
    expect(parse({}).body).toEqual(body);
    const minimal = {
      walk: { ...walk, stride: { cycleMeters: 1.26 } },
      grounding: { ankleHeight: 0.1, maxPelvisOffset: 0.09 },
    };
    expect(parse(minimal).body).toMatchObject(minimal);
    for (const change of [
      { left: [0.46, 0.94] }, { cycleMeters: 0 }, { cycleMeters: 10 },
    ]) expect(() => parse({ walk: { ...walk, stride: { ...stride, ...change } } })).toThrow();
    for (const change of [
      { toeLift: 0.01 }, { halfWidth: 0.04 }, { maxPelvisOffset: 0.6 }, { poses: [pose, pose] },
      { poses: [{ ...pose, left: -1 }] }, { poses: [{ ...pose, right: 1.1 }] },
      ...["run", "walk", "nod", "idle", "show", "unknown"].map(action => ({ poses: [{ ...pose, action }] })),
    ]) expect(() => parse({ grounding: { ...grounding, ...change } })).toThrow();
    for (const gaits of [[walk], [run, run], [{ ...run, metersPerSecond: 9 }], [{ ...run, action: "wave" }]])
      expect(() => parse({ gaits })).toThrow();
  });
  it("rejects dangling, duplicate and incompatible references", () => {
    const actions = [action("idle", "loop"), action("wave"), action("show", "performance")];
    for (const extra of [
      { idle: { base: "missing" } }, { idle: { base: "wave" } }, { idle: { variations: ["idle"] } },
      { idle: { variations: ["wave", "wave"] } }, { bindings: { greet: "missing" } },
      { bindings: { greet: "show" } }, { bindings: { unknown: "wave" } }, { actions: [actions[0], actions[0]] },
      { actions: [action("UpperCase")] }, { actions: [action("wave"), { ...action("wave"), key: undefined }] },
      { actions: [action("wave", "loop", { enter: "../enter.vrma" })] },
      { actions: [action("wave", "oneShot", { exit: "exit.vrma" })] },
      { actions: [action("idle", "loop", { enter: "enter.vrma" })], idle: { base: "idle" } },
      { actions: [action("wave", "oneShot", { layer: "head" })], idle: { variations: ["wave"] } },
    ]) expect(() => parsePackageManifest(JSON.stringify({ ...manifest, actions, ...extra }))).toThrow();
  });
  it("collects motion, audio, subtitles and tagged camera resources", () => {
    const show = action("show", "performance", { audio: "music.wav", subtitles: "lyrics.srt", camera: { kind: "track", file: "camera.glb" } });
    const pack = parsePackageManifest(JSON.stringify({ ...manifest, actions: [show] }));
    expect(packageAnimationFiles(pack)).toEqual(["show.vrma"]);
    expect(packageAudioFiles(pack)).toEqual(["music.wav"]);
    expect(packageSubtitleFiles(pack)).toEqual(["lyrics.srt"]);
    expect(packageCameraFiles(pack)).toEqual(["camera.glb"]);
    expect(primaryPlaybackFile(pack.actions[0]!.playback)).toBe("show.vrma");
    for (const extra of [{ layer: "head" }, { blending: "additive" }, { reference: "ref.vrma" }, { audio: "../music.wav" },
      { cameraTrack: "camera.glb" }, { camera: { kind: "track", file: "camera.glb", keys: [] } },
      { camera: { kind: "presets", keys: [] } }, { camera: { kind: "presets", keys: [{ at: 1, view: "center" }, { at: 0, view: "closeup" }] } },
    ]) expect(() => parsePackageManifest(JSON.stringify({ ...manifest, actions: [{ ...show, playback: { ...show.playback, ...extra } }] }))).toThrow();
    expect(() => parsePackageManifest(JSON.stringify({ ...manifest, actions: [action("show", "performance", { camera: { kind: "presets", keys: [{ at: 0, view: "center" }] } })] }))).not.toThrow();
  });
  it("validates additive references and rejects incompatible layers", () => {
    const pack = parsePackageManifest(JSON.stringify({ ...manifest, actions: [action("nod", "oneShot", { layer: "head", reference: "neutral.vrma" })] }));
    expect(packageAnimationFiles(pack)).toEqual(["nod.vrma", "neutral.vrma"]);
    for (const extra of [{ layer: "body", blending: "additive" }, { layer: "upperBody", reference: "neutral.vrma" }, { layer: "head", reference: "../outside.vrma" }, { layer: "hands" }])
      expect(() => parsePackageManifest(JSON.stringify({ ...manifest, actions: [action("nod", "oneShot", extra)] }))).toThrow();
  });
  it("validates GLB framing and rejects external resources and damaged containers", async () => {
    const { cameraGlb } = await import("./cameraGlbFixture.mjs");
    expect(() => validateCameraGlb(cameraGlb())).not.toThrow();
    for (const bytes of [Buffer.from("{}"), cameraGlb().subarray(0, 80),
      cameraGlb({ mutate: document => { document.buffers[0]!.uri = "outside.bin"; } }),
      cameraGlb({ mutate: document => { document.cameras = []; } }),
    ]) expect(() => validateCameraGlb(bytes)).toThrow();
    const camera = { kind: "track", file: "camera.glb", referenceHeight: 1.6, animation: "Camera", shots: [{ at: 0, node: "MainCamera" }, { at: 2, node: "OrthoCamera" }] };
    expect(() => parsePackageManifest(JSON.stringify({ ...manifest, actions: [action("show", "performance", { camera })] }))).not.toThrow();
    for (const extra of [{ referenceHeight: 0 }, { shots: [] }, { shots: [{ at: 1, node: "Camera" }] }, { shots: [{ at: 0, node: "Camera" }, { at: 0, node: "Other" }] }])
      expect(() => parsePackageManifest(JSON.stringify({ ...manifest, actions: [action("show", "performance", { camera: { ...camera, ...extra } })] }))).toThrow();
  });
  it("rejects a manifest from the preceding unsupported format", () => {
    expect(() => parsePackageManifest(JSON.stringify({ ...manifest, formatVersion: 2 }))).toThrow();
  });
  it("supports optional multiline persona on character manifests and validates action packs", () => {
    const withPersona = parsePackageManifest(JSON.stringify({
      ...manifest,
      persona: "第一行性格\n第二行设定",
    }));
    expect(withPersona.persona).toBe("第一行性格\n第二行设定");
    expect(() =>
      parsePackageManifest(JSON.stringify({ ...manifest, persona: "x".repeat(20_001) })),
    ).toThrow();
    expect(() =>
      parsePackageManifest(JSON.stringify({ ...manifest, persona: "bad\u0007text" })),
    ).toThrow();

    const actionPack = actionPackManifestSchema.parse({
      formatVersion: 3,
      kind: "actions",
      name: "日常动作包",
      version: "1.0.0",
      actions: [action("wave"), action("dance", "performance")],
    });
    expect(packageAnimationFiles(actionPack)).toEqual(["wave.vrma", "dance.vrma"]);
    expect(() =>
      actionPackManifestSchema.parse({
        formatVersion: 3,
        kind: "actions",
        name: "空包",
        version: "1.0.0",
        actions: [],
      }),
    ).toThrow();
    expect(() =>
      actionPackManifestSchema.parse({
        formatVersion: 3,
        kind: "actions",
        name: "重名包",
        version: "1.0.0",
        actions: [action("wave"), action("wave")],
      }),
    ).toThrow(/唯一/);
  });
  it("accepts an empty catalog and Unicode resource paths", () => {
    expect(parsePackageManifest(JSON.stringify(manifest)).actions).toEqual([]);
    expect(isPackagePath("动作/招手.vrma")).toBe(true);
  });
  it("rejects duplicated escaped keys, unknown fields and author supplied IDs", () => {
    expect(() =>
      parsePackageManifest(
        JSON.stringify(manifest).replace(
          '"name":"测试包"',
          '"name":"测试包","na\\u006de":"替换"',
        ),
      ),
    ).toThrow(/重复/);
    expect(() =>
      parsePackageManifest(
        JSON.stringify({ ...manifest, packageId: "builtin:default" }),
      ),
    ).toThrow();
    expect(() =>
      parsePackageManifest(
        JSON.stringify({
          ...manifest,
          systemActions: { wave: { file: "wave.vrma" } },
        }),
      ),
    ).toThrow();
  });
  it.each([
    "../outside.png",
    "/absolute.png",
    "C:/file",
    "a\\b",
    "a//b",
    "NUL.png",
    "a./b",
    "a /b",
    "a:b",
    "https://site/image",
    "a/../b",
  ])("rejects unsafe path %s", (path) =>
    expect(isPackagePath(path)).toBe(false),
  );
  it("extracts safe resources and reports actual files", async () => {
    const progress: number[] = [];
    expect(
      await extract(
        [
          { name: "manifest.json", data: JSON.stringify(manifest) },
          { name: "动作/挥手.vrma", data: "test" },
        ],
        undefined,
        (n) => progress.push(n),
      ),
    ).toEqual(["manifest.json", "动作/挥手.vrma"]);
    expect(progress).toEqual([1, 2]);
  });
  it.each(["../outside.txt", "NUL.png"])("rejects unsafe archive path %s before writing files", async (name) => {
    await expect(extract([{ name, data: "x" }])).rejects.toThrow();
    expect(await readdir(directories.at(-1)!)).toEqual(["pack.zip"]);
  });
  it("rejects case insensitive duplicates and symlinks", async () => {
    await expect(
      extract([
        { name: "a.png", data: "x" },
        { name: "A.png", data: "y" },
      ]),
    ).rejects.toThrow(/重复/);
    await expect(
      extract([{ name: "link", data: "../other", mode: 0xa000 }]),
    ).rejects.toThrow(/链接/);
  });
  it("rejects implicit directory and file conflicts in either order", async () => {
    await expect(
      extract([
        { name: "Dir/file", data: "x" },
        { name: "dir", data: "y" },
      ]),
    ).rejects.toThrow(/冲突/);
    await expect(
      extract([
        { name: "dir", data: "x" },
        { name: "Dir/file", data: "y" },
      ]),
    ).rejects.toThrow(/冲突/);
  });
  it("rejects oversized and dishonest entry sizes", async () => {
    await expect(
      extract([{ name: "large.vrm", data: "x", size: 512 * 1024 ** 2 + 1 }]),
    ).rejects.toThrow(/过大/);
    await expect(
      extract([{ name: "bad.vrm", data: "longer than declared", size: 1 }]),
    ).rejects.toThrow();
  });
  it("cancels between entries before writing the next resource", async () => {
    const controller = new AbortController();
    await expect(
      extract(
        [
          { name: "a", data: "one" },
          { name: "b", data: "two" },
        ],
        controller.signal,
        () => controller.abort(),
      ),
    ).rejects.toThrow();
    expect(await readdir(join(directories.at(-1)!, "stage"))).toEqual(["a"]);
  });
  it("reads PNG dimensions before decoding and rejects unknown image data", () => {
    const png = Buffer.alloc(24);
    Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]).copy(png);
    png.writeUInt32BE(100000, 16);
    png.writeUInt32BE(512, 20);
    expect(readImageHeader(png).width).toBe(100000);
    expect(() => readImageHeader(Buffer.from("not an image"))).toThrow();
  });
  it("accepts UTF-8 SRT with explicit intervals, gaps, multiline text and skipped cue numbers", () => {
    const source = "\uFEFF1\r\n00:00:00,100 --> 00:00:00,900\r\n第一行\r\n第二行\r\n\r\n3\r\n00:00:01,100 --> 00:00:02,500\r\n下一句\r\n";
    expect(validatePackageSrt(Buffer.from(source))).toBe(2.5);
    const unicode = `1\n00:00:00,000 --> 00:00:01,000\n${"🎵".repeat(1000)}`;
    expect(validatePackageSrt(Buffer.from(unicode))).toBe(1);
  });
  it("rejects malformed, overlapping, unbounded or ambiguous SRT cues", () => {
    const cue = "1\n00:00:00,100 --> 00:00:00,900\n测试";
    for (const source of [
      "", cue.replace("1\n", "2\n"), cue.replace("1\n", "2147483648\n"),
      cue.replace("00:00:00,900", "00:00:00,100"),
      cue.replace("00:00:00,900", "00:00:60,000"),
      cue.replace("00:00:00,900", "01:00:00,001"),
      cue.replace("00:00:00,100", "00:00:00.100"),
      cue.replace("测试", ""), cue.replace("测试", "测试\t文本"),
      cue.replace("测试", "\u0000"), cue.replace("测试", "字".repeat(1001)),
      `${cue}\n\n1\n00:00:01,000 --> 00:00:02,000\n重复编号`,
      `${cue}\n\n2\n00:00:00,800 --> 00:00:02,000\n重叠`,
    ]) expect(() => validatePackageSrt(Buffer.from(source))).toThrow(/字幕/);
    expect(() => validatePackageSrt(new Uint8Array([255]))).toThrow(/UTF-8/);
    expect(() => validatePackageSrt(Buffer.alloc(1024 ** 2 + 1))).toThrow(/1 MiB/);
    expect(() => validatePackageSrt(Buffer.from(Array.from({ length: 4097 }, () => cue).join("\n\n")))).toThrow(/4096/);
  });
  it("validates basic VRMA 1.0 GLB headers and rejects malformed or external-uri files", async () => {
    const { packGlb } = await import("./cameraGlbFixture.mjs");
    const valid = packGlb({
      asset: { version: "2.0" },
      animations: [{ name: "Wave", channels: [], samplers: [] }],
      extensions: { VRMC_vrm_animation: { specVersion: "1.0" } },
    });
    expect(() => validateVrmaGlb(valid)).not.toThrow();
    const dir = await mkdtemp(join(tmpdir(), "katarune-vrma-test-"));
    directories.push(dir);
    const validPath = join(dir, "wave.vrma");
    await writeFile(validPath, valid);
    await expect(validateVrmaFile(validPath, valid.length)).resolves.toBeUndefined();

    const invalidCases = [
      Buffer.from("plain text not glb"),
      packGlb({ asset: { version: "2.0" }, animations: [{}] }),
      packGlb({ asset: { version: "2.0" }, animations: [], extensions: { VRMC_vrm_animation: { specVersion: "1.0" } } }),
      packGlb({
        asset: { version: "2.0" },
        animations: [{}],
        extensions: { VRMC_vrm_animation: { specVersion: "1.0" } },
        buffers: [{ byteLength: 4, uri: "external.bin" }],
      }),
    ];
    for (const [index, bytes] of invalidCases.entries()) {
      expect(() => validateVrmaGlb(bytes)).toThrow(/VRMA/);
      const badPath = join(dir, `bad-${index}.vrma`);
      await writeFile(badPath, bytes);
      await expect(validateVrmaFile(badPath, bytes.length)).rejects.toThrow(/VRMA/);
    }
  });
  it("validates basic audio file headers by extension", async () => {
    const dir = await mkdtemp(join(tmpdir(), "katarune-audio-test-"));
    directories.push(dir);
    const wavPath = join(dir, "track.wav");
    await writeFile(wavPath, Buffer.from("RIFF\x24\x00\x00\x00WAVEfmt "));
    await expect(validateAudioFileHeader(wavPath, ".wav")).resolves.toBeUndefined();
    const mp3Path = join(dir, "track.mp3");
    await writeFile(mp3Path, Buffer.from("ID3\x03\x00\x00\x00\x00\x00\x00"));
    await expect(validateAudioFileHeader(mp3Path, ".mp3")).resolves.toBeUndefined();
    const fakeMp3Path = join(dir, "fake.mp3");
    await writeFile(fakeMp3Path, Buffer.from("not an audio file"));
    await expect(validateAudioFileHeader(fakeMp3Path, ".mp3")).rejects.toThrow(/配乐/);
  });
});

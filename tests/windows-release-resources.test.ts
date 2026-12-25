import { spawnSync } from "node:child_process";
import { mkdtempSync, mkdirSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { afterEach, describe, expect, it } from "vitest";
import { createHash } from "node:crypto";

const roots: string[] = [];
function fixture() {
  const root = mkdtempSync(join(tmpdir(), "katarune-release-"));
  roots.push(root);
  for (const file of ["LICENSE.txt", "characters/default-package/portrait.png", "asr/sensevoice-int8/model.int8.onnx",
    "asr/sensevoice-int8/tokens.txt", "asr/sensevoice-int8/LICENSE", "asr/silero-vad/model.onnx",
    "asr/silero-vad/LICENSE", "asr-worker.cjs", "vad-segmenter.cjs", "avatar/KataruneAvatar.exe",
    "avatar/UnityPlayer.dll", "characters/default-package/avatar/model.vrm"]) {
    mkdirSync(dirname(join(root, file)), { recursive: true });
    writeFileSync(join(root, file), "fixture");
  }
  mkdirSync(join(root, "live-media"));
  const mediaFiles = ["ffmpeg.exe", "ffprobe.exe", "mediamtx.exe", "media-supervisor.exe", "avcodec-62.dll", "avdevice-62.dll", "avfilter-11.dll", "avformat-62.dll", "avutil-60.dll", "swresample-6.dll", "swscale-9.dll"];
  for (const file of [...mediaFiles, "ffmpeg-LICENSE.txt", "mediamtx-LICENSE", "SOURCES.md", "media-supervisor.cs"]) writeFileSync(join(root, "live-media", file), "fixture");
  writeFileSync(join(root, "live-media/checksums.json"), JSON.stringify(Object.fromEntries(mediaFiles.map(file => [file, createHash("sha256").update("fixture").digest("hex")]))));
  writeFileSync(join(root, "live-media/manifest.json"), JSON.stringify({ ffmpeg: { sha256: "fixture" }, mediamtx: { sha256: "fixture" } }));
  mkdirSync(join(root, "avatar/MonoBleedingEdge"));
  mkdirSync(join(root, "avatar/KataruneAvatar_Data"));
  const manifest = JSON.stringify({ formatVersion: 4, model: "avatar/model.vrm", portrait: "portrait.png", actions: [] });
  writeFileSync(join(root, "characters/default-package/manifest.json"), manifest);
  return root;
}
function verify(root: string) {
  return spawnSync(process.execPath, [resolve("scripts/verify-windows-resources.mjs"), root], { encoding: "utf8" });
}
afterEach(() => { for (const root of roots.splice(0)) rmSync(root, { recursive: true, force: true }); });

describe("Windows packaged resources", () => {
  it("requires the bundled live encoder and process supervisor", () => {
    const root = fixture(); rmSync(join(root, "live-media/media-supervisor.exe"));
    expect(verify(root).status).not.toBe(0); expect(verify(root).stderr).toContain("media-supervisor.exe");
  });
  it("rejects a corrupted bundled media DLL", () => {
    const root = fixture(); writeFileSync(join(root, "live-media/avcodec-62.dll"), "corrupt");
    expect(verify(root).status).not.toBe(0); expect(verify(root).stderr).toContain("checksum mismatch: avcodec-62.dll");
  });
  it("accepts a complete bundle and rejects a missing VRM", () => {
    const root = fixture();
    expect(verify(root).status).toBe(0);
    rmSync(join(root, "characters/default-package/avatar/model.vrm"));
    expect(verify(root).stderr).toContain("model.vrm");
    expect(verify(root).status).not.toBe(0);
  });
  it("checks the source package without a built Player and rejects an old Unity-only model", () => {
    const resources = fixture();
    const root = mkdtempSync(join(tmpdir(), "katarune-source-"));
    roots.push(root);
    writeFileSync(join(root, "LICENSE"), "fixture");
    renameSync(resources, join(root, "resources"));
    rmSync(join(root, "resources/avatar"), { recursive: true });
    const check = () => spawnSync(process.execPath, ["--input-type=module", "-e",
      "import { verifyWindowsResources } from './scripts/verify-windows-resources.mjs'; await verifyWindowsResources(process.argv[1]);", root], { encoding: "utf8" });
    expect(check().status).toBe(0);
    const oldModel = join(root, "unity/KataruneAvatar/Assets/KataruneLocal/Models/default-avatar.vrm");
    mkdirSync(dirname(oldModel), { recursive: true });
    renameSync(join(root, "resources/characters/default-package/avatar/model.vrm"), oldModel);
    const result = check();
    expect(result.status).not.toBe(0);
    expect(result.stderr).toContain("model.vrm");
  });
  it("rejects missing Unity runtime dependencies", () => {
    const root = fixture();
    rmSync(join(root, "avatar/UnityPlayer.dll"));
    expect(verify(root).stderr).toContain("UnityPlayer.dll");
  });
  it("checks referenced actions and rejects empty ASR models", () => {
    const root = fixture();
    writeFileSync(join(root, "asr/silero-vad/model.onnx"), "");
    expect(verify(root).stderr).toContain("model.onnx");
    writeFileSync(join(root, "asr/silero-vad/model.onnx"), "fixture");
    writeFileSync(join(root, "characters/default-package/manifest.json"), JSON.stringify({
      formatVersion: 4, model: "avatar/model.vrm", portrait: "portrait.png",
      actions: [{ key: "idle", playback: { kind: "loop", motion: "Motions/idle.vrma" } }] }));
    expect(verify(root).stderr).toContain("idle.vrma");
  });
  it("requires the subtitles referenced by a packaged dance", () => {
    const root = fixture();
    const runtime = join(root, "characters/default-package");
    mkdirSync(join(runtime, "Dances"));
    for (const file of ["dance.vrma", "music.wav", "lyrics.srt", "camera.glb"]) writeFileSync(join(runtime, "Dances", file), "fixture");
    writeFileSync(join(root, "characters/default-package/manifest.json"), JSON.stringify({
      formatVersion: 4, model: "avatar/model.vrm", portrait: "portrait.png",
      actions: [{ id: "dance", name: "舞蹈", playback: {
        kind: "performance", motion: "Dances/dance.vrma", audio: "Dances/music.wav", subtitles: "Dances/lyrics.srt", camera: { kind: "track", file: "Dances/camera.glb" } } }] }));
    expect(verify(root).status).toBe(0);
    rmSync(join(runtime, "Dances/lyrics.srt"));
    const result = verify(root);
    expect(result.status).not.toBe(0);
    expect(result.stderr).toContain("lyrics.srt");
    writeFileSync(join(runtime, "Dances/lyrics.srt"), "fixture");
    rmSync(join(runtime, "Dances/camera.glb"));
    expect(verify(root).stderr).toContain("camera.glb");
  });
});

describe("Windows release versions", () => {
  function releaseFixture() {
    const root = mkdtempSync(join(tmpdir(), "katarune-version-"));
    roots.push(root);
    const pkg = { name: "katarune", version: "1.2.3" };
    writeFileSync(join(root, "package.json"), JSON.stringify(pkg));
    writeFileSync(join(root, "package-lock.json"), JSON.stringify({ version: pkg.version, packages: { "": pkg } }));
    return root;
  }

  function runReleaseCheck(source: string, root: string) {
    return spawnSync(process.execPath, ["--input-type=module", "-e", source, root], { encoding: "utf8" });
  }

  it("rejects either stale root version in the npm lockfile", () => {
    const root = releaseFixture();
    const check = () => runReleaseCheck(`
      import { readReleasePackage } from "./scripts/verify-windows-release.mjs";
      readReleasePackage(process.argv[1]);
    `, root);
    expect(check().status).toBe(0);
    for (const [top, inner] of [["1.2.2", "1.2.3"], ["1.2.3", "1.2.2"]]) {
      writeFileSync(join(root, "package-lock.json"), JSON.stringify({ version: top, packages: { "": { version: inner } } }));
      expect(check().stderr).toContain("package-lock.json versions must match");
    }
  });

  it("rejects a stale Player or the wrong GitHub source in an otherwise current payload", () => {
    const root = releaseFixture();
    mkdirSync(join(root, "avatar"));
    const playerVersionPath = join(root, "avatar", "app-version.txt");
    writeFileSync(playerVersionPath, "1.2.3\n");
    const check = (setup = "") => runReleaseCheck(`
      import { mkdirSync, copyFileSync, writeFileSync } from "node:fs";
      import { join } from "node:path";
      import { createPackage } from "@electron/asar";
      import github from "./src/shared/githubRelease.json" with { type: "json" };
      import { readReleasePackage, verifyWindowsPayloadVersion } from "./scripts/verify-windows-release.mjs";
      const root = process.argv[1];
      mkdirSync(join(root, "app"), { recursive: true });
      copyFileSync(join(root, "package.json"), join(root, "app/package.json"));
      await createPackage(join(root, "app"), join(root, "app.asar"));
      const feed = { provider: "github", ...github, updaterCacheDirName: "katarune-runtime-v1-updater" };
      ${setup}
      writeFileSync(join(root, "app-update.yml"), JSON.stringify(feed));
      verifyWindowsPayloadVersion(root, readReleasePackage(root));
    `, root);
    expect(check().status).toBe(0);
    expect(check('feed.updaterCacheDirName = "katarune-updater";').stderr).toContain("invalid update configuration");
    expect(check('feed.repo = "other";').stderr).toContain("invalid update configuration");
    writeFileSync(playerVersionPath, "1.2.2\n");
    expect(check().stderr).toContain("Unity Player version is stale");
  });

  it("checks the installer name, metadata version, blockmap and installer hash", () => {
    const root = releaseFixture();
    const installer = "Katarune-Setup-1.2.3.exe";
    const sha512 = createHash("sha512").update("fixture").digest("base64");
    const writeMetadata = (version: string, path: string) => writeFileSync(join(root, "latest.yml"),
      `version: ${version}\npath: ${path}\nsha512: ${sha512}\nfiles:\n  - url: ${path}\n    sha512: ${sha512}\n    size: 7\n`);
    const check = () => runReleaseCheck(`
      import { verifyWindowsReleaseArtifacts } from "./scripts/verify-windows-release.mjs";
      await verifyWindowsReleaseArtifacts(process.argv[1], "1.2.3");
    `, root);
    writeFileSync(join(root, installer), "fixture");
    writeFileSync(join(root, `${installer}.blockmap`), "fixture");
    writeMetadata("1.2.3", installer);
    expect(check().status).toBe(0);
    writeMetadata("1.2.2", installer);
    expect(check().stderr).toContain("current product version");
    writeMetadata("1.2.3", "../" + installer);
    expect(check().stderr).toContain("current product version");
    writeMetadata("1.2.3", installer);
    writeFileSync(join(root, installer), "changed");
    expect(check().stderr).toContain("installer SHA-512");
    rmSync(join(root, `${installer}.blockmap`));
    expect(check().stderr).toContain("installer size or blockmap");
  });
});

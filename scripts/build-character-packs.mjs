import { spawn } from "node:child_process";
import { randomUUID } from "node:crypto";
import { once } from "node:events";
import { lstat, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { basename, join, resolve } from "node:path";
import { pathToFileURL } from "node:url";
import { loadBodyLibrary } from "../src/main/characters/bodyLibrary.ts";
import { hashFile, parseActionPackManifest, parsePackageManifest, readImageHeader } from "../src/main/characters/packageArchive.ts";
import { createRuntimeCharacterPackage } from "../src/main/characters/runtimeCharacterPackage.ts";
import { writePackageZip } from "../src/main/characters/zipWriter.ts";
import { packageAnimationFiles, packageAudioFiles, packageCameraFiles, packageSubtitleFiles } from "../src/shared/characterPackages.ts";
import { bodyRoot } from "./body-types.mjs";
import { preflight } from "./character-preflight.mjs";
import { loadNativeCharacter } from "./native-character.mjs";
import { nativeRosterSchema } from "../src/main/characters/nativeRoster.ts";

const staging = resolve(".test-dist/pack-staging");
const player = resolve(process.env.KATARUNE_AVATAR_PLAYER ?? "unity/KataruneAvatar/Builds/Windows/KataruneAvatar.exe");
const nativeFolder = resolve(".test-dist/native-characters");
const output = resolve("output/character-packs");

export async function images(pkg, folder) {
  const file = join(folder, "package.json");
  const portrait = join(folder, "portrait.png");
  const thumbnail = join(folder, "thumbnail.png");
  // Take a standing portrait, even when the package has a long arrival.
  await writeFile(file, JSON.stringify({ ...pkg, entrance: undefined, idle: { base: pkg.idle.base, variations: [] } }));
  const child = spawn(player, [
    "-force-d3d11", "-screen-fullscreen", "0", "-screen-width", "512", "-screen-height", "640",
    "-logFile", join(folder, "render.log"), "--exit-on-error", "--exit-after-capture",
    "--capture-delay", "0.8", "--screenshot", portrait,
  ], {
    windowsHide: true, timeout: 90000, stdio: "ignore",
    env: { ...process.env, KATARUNE_CHARACTER_PACKAGE: file, KATARUNE_PACK_IMAGES: "1" },
  });
  const [code] = await once(child, "exit");
  if (code !== 0) throw new Error("人物立绘渲染失败，请检查开发 Player。");
  for (const [path, w, h] of [[portrait, 768, 1024], [thumbnail, 384, 384]]) {
    const { width, height, mime } = readImageHeader(await readFile(path));
    if (mime !== "image/png" || width !== w || height !== h)
      throw new Error("立绘尺寸错误，请重新构建开发 Player。");
  }
  return { portrait, thumbnail };
}

function pathsFor(manifest) {
  return new Set([manifest.model, manifest.portrait, manifest.thumbnail,
    ...packageAnimationFiles(manifest), ...packageAudioFiles(manifest),
    ...packageCameraFiles(manifest), ...packageSubtitleFiles(manifest)].filter(Boolean));
}

export async function writeArchive(manifest, fileFor, destination) {
  const paths = pathsFor(manifest);
  await writePackageZip([
    { name: "manifest.json", data: JSON.stringify(manifest, null, 2) + "\n" },
    ...[...paths].map(name => ({ name, filePath: fileFor(name) })),
  ], destination, staging);
  console.log(basename(destination), manifest.actions.length, "项动作");
}

async function nativePackage(entry, library, source = nativeFolder) {
  const { id } = entry;
  const raw = await loadNativeCharacter(id, source);
  const files = new Map([["avatar/model.prefab.bundle", raw.model]]);
  const own = raw.actions.filter(a => a.playback.motion === join(source, id, a.key + ".bundle"));
  const entrance = own.find(a => a.id === raw.entrance)?.key;
  const manifest = parsePackageManifest(JSON.stringify({
    formatVersion: 3, version: raw.version, name: entry.name,
    native: { packageId: entry.packageId, platform: "StandaloneWindows64",
      modelSha256: await hashFile(raw.model, new AbortController().signal) },
    portrait: "avatar/portrait.png", thumbnail: "avatar/thumbnail.png", model: "avatar/model.prefab.bundle",
    bodyType: entry.bodyType, body: raw.body, entrance,
    idle: { variations: raw.idle.variations.map(id => own.find(a => a.id === id)?.key) },
    expressions: entry.expressions, aiWhitelist: entry.aiWhitelist,
    actions: own.map(({ key, playback }) => {
      const motion = "actions/" + key + "/motion.bundle";
      files.set(motion, playback.motion);
      const action = entry.actions.find(a => a.key === key);
      return { key, name: action?.name ?? key, description: action?.description ?? key, playback: { ...playback, motion } };
    }),
  }));
  const actions = manifest.actions.map(a => ({ ...a, id: randomUUID() }));
  const runtime = createRuntimeCharacterPackage({ id: randomUUID(), manifest, actions }, path => files.get(path), library);
  const report = await preflight(runtime, []);
  if (!report.ok) throw new Error(report.errors.join(" / "));
  return { manifest, runtime, files };
}

// A complete authored folder only needs validation and ZIP assembly. No Unity,
// portrait generation, catalog update or character-specific defaults.
async function packFolder(folder, destination) {
  const root = resolve(folder);
  const manifestPath = join(root, "manifest.json");
  if (!(await lstat(manifestPath)).isFile()) throw new Error("清单必须是普通文件。");
  const manifest = parsePackageManifest(await readFile(manifestPath, "utf8"));
  const files = new Map();
  for (const file of pathsFor(manifest)) {
    let path = root;
    for (const part of file.split("/")) {
      path = join(path, part);
      if ((await lstat(path)).isSymbolicLink()) throw new Error("资源路径不能使用符号链接 " + file);
    }
    if (!(await lstat(path)).isFile()) throw new Error("资源必须是普通文件 " + file);
    files.set(file, path);
  }
  if (manifest.native && manifest.native.modelSha256 !== await hashFile(files.get(manifest.model), new AbortController().signal))
    throw new Error("模型摘要与清单不匹配。");
  await writeArchive(manifest, file => files.get(file), resolve(destination ?? root + ".katarune-character"));
}

async function buildPacks() {
  await mkdir(staging, { recursive: true });
  const root = resolve("resources/characters/default-package");
  const builtin = parsePackageManifest(await readFile(join(root, "manifest.json"), "utf8"));
  await writeArchive(builtin, path => join(root, path), join(output, "default.katarune-character"));
  for (const key of ["daily", "interaction", "dance"]) {
    const dir = resolve("resources/shared-actions", key);
    const manifest = parseActionPackManifest(await readFile(join(dir, "manifest.json"), "utf8"));
    await writeArchive(manifest, path => join(dir, path), join(output, key + ".zip"));
  }
  const source = process.env.KATARUNE_CHARACTER_SOURCE;
  if (!source) return;
  const roster = nativeRosterSchema.parse(JSON.parse(await readFile(join(source, "nativeRoster.json"), "utf8")));
  const library = await loadBodyLibrary(bodyRoot);
  for (const entry of roster) {
    const { id } = entry;
    const { manifest, runtime, files } = await nativePackage(entry, library);
    const temp = await mkdtemp(join(staging, id + "-"));
    try {
      const { portrait, thumbnail } = await images(runtime, temp);
      files.set(manifest.portrait, portrait);
      files.set(manifest.thumbnail, thumbnail);
      await writeArchive(manifest, path => files.get(path), join(output, id + ".katarune-character"));
    } finally { await rm(temp, { recursive: true, force: true }); }
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href)
  await (process.argv[2] ? packFolder(process.argv[2], process.argv[3]) : buildPacks());

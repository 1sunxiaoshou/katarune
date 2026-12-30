import { renderBatch } from "./character-preview.mjs";
import { randomUUID } from "node:crypto";
import { lstat, mkdir, mkdtemp, readFile, rm } from "node:fs/promises";
import { basename, join, resolve } from "node:path";
import { pathToFileURL } from "node:url";
import { loadBodyLibrary } from "../src/main/characters/bodyLibrary.ts";
import { hashFile, parseActionPackManifest, parsePackageManifest } from "../src/main/characters/packageArchive.ts";
import { createRuntimeCharacterPackage } from "../src/main/characters/runtimeCharacterPackage.ts";
import { writePackageZip } from "../src/main/characters/zipWriter.ts";
import { packageAnimationFiles, packageAudioFiles, packageCameraFiles, packageSubtitleFiles } from "../src/shared/characterPackages.ts";
import { bodyRoot } from "./body-types.mjs";
import { preflight } from "./character-preflight.mjs";
import { loadNativeCharacter } from "./native-character.mjs";
import { nativeRosterSchema } from "../src/main/characters/nativeRoster.ts";

const staging = resolve(".test-dist/pack-staging");
const player = resolve(process.env.KATARUNE_AVATAR_PLAYER ?? "unity/KataruneAvatar/Builds/Windows-v1/KataruneAvatar.exe");
const nativeFolder = resolve(".test-dist/native-characters");
const output = resolve("output/character-packs");

export async function images(pkg, folder, executable = player) {
  await renderBatch(executable, folder, [{ runtime: pkg }], { portraits: true });
  return { portrait: join(folder, "0", "portrait.png"), thumbnail: join(folder, "0", "thumbnail.png") };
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
    formatVersion: 4, version: raw.version, name: entry.name,
    native: { packageId: entry.packageId, platform: "StandaloneWindows64",
      modelSha256: await hashFile(raw.model, new AbortController().signal) },
    portrait: "avatar/portrait.png", thumbnail: "avatar/thumbnail.png", model: "avatar/model.prefab.bundle",
    bodyType: entry.bodyType, body: raw.body, entrance,
    idle: { variations: raw.idle.variations.map(id => own.find(a => a.id === id)?.key) },
    expressions: entry.expressions, aiExpressions: entry.aiWhitelist.expressions,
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
  await writeArchive(manifest, file => files.get(file), resolve(destination ?? root + ".zip"));
}

async function buildPacks() {
  await mkdir(staging, { recursive: true });
  const root = resolve("resources/characters/default-package");
  const builtin = parsePackageManifest(await readFile(join(root, "manifest.json"), "utf8"));
  await writeArchive(builtin, path => join(root, path), join(output, "default.zip"));
  const dir = resolve("resources/shared-actions");
  const manifest = parseActionPackManifest(await readFile(join(dir, "manifest.json"), "utf8"));
  await writeArchive(manifest, path => join(dir, path), join(output, "default-actions.zip"));
  const source = process.env.KATARUNE_CHARACTER_SOURCE;
  if (!source) return;
  const roster = nativeRosterSchema.parse(JSON.parse(await readFile(join(source, "nativeRoster.json"), "utf8")));
  if (roster.some(entry => entry.id === "default-actions"))
    throw new Error("角色 ID default-actions 与共享动作包文件名冲突。");
  const library = await loadBodyLibrary(bodyRoot);
  const temp = await mkdtemp(join(staging, "portraits-"));
  try {
    const items = [];
    for (const entry of roster) items.push({ id: entry.id, ...await nativePackage(entry, library) });
    await renderBatch(player, temp, items, { portraits: true });
    for (const [index, { id, manifest, files }] of items.entries()) {
      const folder = join(temp, String(index));
      files.set(manifest.portrait, join(folder, "portrait.png"));
      files.set(manifest.thumbnail, join(folder, "thumbnail.png"));
      await writeArchive(manifest, path => files.get(path), join(output, id + ".zip"));
    }
  } finally { await rm(temp, { recursive: true, force: true }); }
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href)
  await (process.argv[2] ? packFolder(process.argv[2], process.argv[3]) : buildPacks());

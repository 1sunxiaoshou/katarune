import { spawn } from "node:child_process";
import { randomUUID } from "node:crypto";
import { once } from "node:events";
import { mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { basename, join, resolve } from "node:path";
import { pathToFileURL } from "node:url";
import { loadBodyLibrary } from "../src/main/characters/bodyLibrary.ts";
import { parseActionPackManifest, parsePackageManifest, readImageHeader } from "../src/main/characters/packageArchive.ts";
import { createRuntimeCharacterPackage } from "../src/main/characters/runtimeCharacterPackage.ts";
import { writePackageZip } from "../src/main/characters/zipWriter.ts";
import { packageAnimationFiles, packageAudioFiles, packageCameraFiles, packageSubtitleFiles } from "../src/shared/characterPackages.ts";
import { bodyRoot, installBodyCatalog } from "./body-types.mjs";
import { preflight } from "./character-preflight.mjs";
import { loadNativeCharacter } from "./native-character.mjs";
import { nativeIds, nativeEntry } from "../src/main/characters/nativeRoster.ts";

const labels = { "show-01": "休闲待机 01", "show-02": "休闲待机 02", entrance: "编队入场" };
const expressions = [
  ["happy", "开心", "微笑时的眉眼", "Brow_Smily"],
  ["shy", "害羞", "略带羞涩", "Brow_Shy"],
  ["sad", "难过", "为事情感到担忧", "Brow_Trouble"],
  ["angry", "生气", "对事情表示不满", "Brow_Angry"],
  ["surprised", "惊讶", "听到意外的消息", "Brow_Up"],
].map(([key, name, description, source]) => ({ key, name, description, source }));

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

export async function writeArchive(manifest, fileFor, destination) {
  const paths = new Set([manifest.model, manifest.portrait, manifest.thumbnail,
    ...packageAnimationFiles(manifest), ...packageAudioFiles(manifest),
    ...packageCameraFiles(manifest), ...packageSubtitleFiles(manifest)].filter(Boolean));
  await writePackageZip([
    { name: "manifest.json", data: JSON.stringify(manifest, null, 2) + "\n" },
    ...[...paths].map(name => ({ name, filePath: fileFor(name) })),
  ], destination, staging);
  console.log(basename(destination), manifest.actions.length, "项动作");
}

export async function nativePackage(id, library, source = nativeFolder) {
  const raw = await loadNativeCharacter(id, source);
  const entry = nativeEntry(id);
  const files = new Map([["avatar/model.prefab.bundle", raw.model]]);
  const own = raw.actions.filter(a => a.playback.motion === join(source, id, a.key + ".bundle"));
  const entrance = own.find(a => a.id === raw.entrance)?.key;
  const manifest = parsePackageManifest(JSON.stringify({
    formatVersion: 3, version: raw.version, name: entry.name,
    portrait: "avatar/portrait.png", thumbnail: "avatar/thumbnail.png", model: "avatar/model.prefab.bundle",
    bodyType: entry.bodyType, body: raw.body, entrance,
    idle: { variations: raw.idle.variations.map(id => own.find(a => a.id === id)?.key) },
    expressions, aiWhitelist: { actions: [], expressions: expressions.map(e => e.key) },
    actions: own.map(({ key, playback }) => {
      const motion = "actions/" + key + "/motion.bundle";
      files.set(motion, playback.motion);
      return { key, name: labels[key] ?? key, description: key === "entrance" ? "首次显示形象时播放。" :
        key.startsWith("show-") ? "空闲时自动播放。" : "人物专属体型动作。", playback: { ...playback, motion } };
    }),
  }));
  const actions = manifest.actions.map(a => ({ ...a, id: randomUUID() }));
  const runtime = createRuntimeCharacterPackage({ id: randomUUID(), manifest, actions }, path => files.get(path), library);
  const report = await preflight(runtime, []);
  if (!report.ok) throw new Error(report.errors.join(" / "));
  return { manifest, runtime, files };
}

async function buildPacks() {
  await mkdir(staging, { recursive: true });
  const library = await loadBodyLibrary(bodyRoot);
  await installBodyCatalog(library.root, join(output, "body-types"));
  const root = resolve("resources/characters/default-package");
  const builtin = parsePackageManifest(await readFile(join(root, "manifest.json"), "utf8"));
  await writeArchive(builtin, path => join(root, path), join(output, "default.katarune-character"));
  for (const key of ["daily", "interaction", "dance"]) {
    const dir = resolve("resources/shared-actions", key);
    const manifest = parseActionPackManifest(await readFile(join(dir, "manifest.json"), "utf8"));
    await writeArchive(manifest, path => join(dir, path), join(output, key + ".zip"));
  }
  for (const id of nativeIds) {
    const { manifest, runtime, files } = await nativePackage(id, library);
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
  await buildPacks();

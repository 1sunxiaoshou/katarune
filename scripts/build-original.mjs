import { randomUUID } from "node:crypto";
import { copyFile, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { isAbsolute, join } from "node:path";
import { pathToFileURL } from "node:url";
import { bodyRoot, installBodyCatalog, slotId } from "./body-types.mjs";
import { originalExpressions } from "./original-expressions.mjs";
import { images, writeArchive } from "./build-character-packs.mjs";
import { loadBodyLibrary, readBodyCatalog } from "../src/main/characters/bodyLibrary.ts";
import { hashFile, parsePackageManifest } from "../src/main/characters/packageArchive.ts";
import { createRuntimeCharacterPackage } from "../src/main/characters/runtimeCharacterPackage.ts";

const defaultSpec = {
  id: "marionette",
  name: "桑多涅",
  version: "2.0.0",
  packageId: "b1f11ff5-e144-4d3e-a77a-339a349c4f6a",
  bodyType: "girl",
  standingRootY: 0.0312,
  idleVariations: ["show-01", "show-02"],
  actions: [
    { key: "show-01", name: "休闲待机 01", description: "桑多涅的第一段专属待机。" },
    { key: "show-02", name: "休闲待机 02", description: "桑多涅与机器人一起查看信件。" },
    { key: "entrance", name: "编队展示", description: "播放一次编队入场、循环与收尾。" },
  ],
};

async function loadSpec() {
  const specPath = process.env.KATARUNE_ORIGINAL_SPEC;
  if (!specPath) return defaultSpec;
  if (!isAbsolute(specPath)) throw new Error("请将 KATARUNE_ORIGINAL_SPEC 设为绝对路径。");
  return JSON.parse(await readFile(specPath, "utf8"));
}

const sha = file => hashFile(file, new AbortController().signal);
export async function originalPackage(root, catalogRoot = bodyRoot, specOverride) {
  if (!root || !isAbsolute(root)) throw new Error("请设置 KATARUNE_ORIGINAL_OUTPUT 绝对路径。");
  const spec = specOverride ?? await loadSpec();
  const id = spec.id ?? "marionette";
  const model = join(root, `${id}.prefab.bundle`);
  const motion = spec.motion ?? JSON.parse(await readFile(new URL("../unity/KataruneAvatar/Assets/Katarune/Resources/OriginalMotion.json", import.meta.url), "utf8"));
  let expressions = originalExpressions;
  try {
    const info = JSON.parse(await readFile(model + ".info.json", "utf8"));
    if (Array.isArray(info.sources) && info.sources.length > 0) {
      const available = new Set(info.sources);
      expressions = originalExpressions.filter(item => available.has(item.source));
    }
  } catch { /* fallback to full list for default Marionette tests without info.json */ }

  const manifest = parsePackageManifest(JSON.stringify({
    formatVersion: 3, name: spec.name, version: spec.version ?? "1.0.0",
    native: {
      packageId: spec.packageId,
      platform: "StandaloneWindows64",
      modelSha256: await sha(model),
      standingRootY: spec.standingRootY,
      motion,
    },
    bodyType: spec.bodyType,
    model: "avatar/model.prefab.bundle",
    portrait: "avatar/portrait.png",
    thumbnail: "avatar/thumbnail.png",
    entrance: spec.entrance,
    idle: { variations: spec.idleVariations ?? [] },
    expressions,
    aiWhitelist: { actions: [], expressions: expressions.map(item => item.key) },
    actions: (spec.actions ?? []).map(({ key, name, description }) => ({
      key, name, description,
      playback: { kind: "oneShot", motion: `actions/${key}.bundle`, blendSeconds: 0.2 },
    })),
  }));
  const library = await loadBodyLibrary(catalogRoot);
  const files = new Map([[manifest.model, model]]);
  for (const { playback } of manifest.actions) files.set(playback.motion, join(root, playback.motion));
  const actions = manifest.actions.map(action => ({ ...action, id: randomUUID() }));
  const runtime = createRuntimeCharacterPackage(
    { id: randomUUID(), manifest, actions }, file => files.get(file), library);
  return { manifest, runtime, library, files, id };
}

async function build(root) {
  if (!root || !isAbsolute(root)) throw new Error("请设置 KATARUNE_ORIGINAL_OUTPUT 绝对路径。");
  const spec = await loadSpec();
  const bodyType = spec.bodyType;
  const staging = await mkdtemp(join(root, "release-"));
  try {
    // Keep action identities and all other profiles. Each updated body bundle
    // contains the ordinary motion and its optional authored mirror together.
    const snapshot = join(staging, "current");
    await installBodyCatalog((await loadBodyLibrary(bodyRoot)).root, staging);
    const catalog = await readBodyCatalog(snapshot);
    const profile = catalog.profiles.find(p => p.bodyType === bodyType);
    await mkdir(join(snapshot, bodyType), { recursive: true });
    if (!profile) throw new Error("缺少体型动作库 " + bodyType);
    const extra = bodyType === "loli" ? ["fall-loop"] : [];
    if (bodyType === "loli" && !profile.actions.some(a => a.key === "fall-loop")) {
      profile.actions.push({
        id: slotId(bodyType, "fall-loop"), key: "fall-loop", name: "下落", description: "空中下落循环。",
        playback: { layer: "body", kind: "loop", motion: "loli/fall-loop.bundle", blendSeconds: 0.1 },
      });
    }
    for (const key of [...extra, "walk", "run", "jump", "land-run", "land-sprint", "jump-walk", "jump-run", "jump-sprint",
      "walk-rise", "walk-descent", "walk-uphill", "walk-downhill",
      "run-rise", "run-descent", "run-uphill", "run-downhill", "run-start", "run-to-walk", "walk-stop-left", "run-stop-left",
      "sprint-start", "sprint", "sprint-to-run", "sprint-stop-left"]) {
      const slot = profile?.actions.find(action => action.key === key);
      if (!slot) throw new Error("缺少共享动作 " + key);
      const motion = bodyType + "/" + key + ".bundle";
      await copyFile(join(root, motion), join(snapshot, motion));
      slot.playback.motion = motion;
      slot.sha256 = await sha(join(snapshot, motion));
    }
    await writeFile(join(snapshot, "manifest.json"), JSON.stringify(catalog, null, 2) + "\n");
    const offline = join(root, "body-types");
    await installBodyCatalog(snapshot, offline);
    const { manifest, runtime, files, id } = await originalPackage(root, offline, spec);
    const { portrait, thumbnail } = await images(runtime, staging);
    files.set(manifest.portrait, portrait);
    files.set(manifest.thumbnail, thumbnail);
    await writeArchive(manifest, file => files.get(file), join(root, `${id}.katarune-character`));
  } finally {
    await rm(staging, { recursive: true, force: true });
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href)
  await build(process.env.KATARUNE_ORIGINAL_OUTPUT);

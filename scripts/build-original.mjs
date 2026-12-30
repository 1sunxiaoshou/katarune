import { randomUUID } from "node:crypto";
import { mkdtemp, readFile, rm } from "node:fs/promises";
import { isAbsolute, join } from "node:path";
import { pathToFileURL } from "node:url";
import { prefabId } from "./native-character.mjs";
import { bodyRoot } from "./body-types.mjs";
import { interactionTimings } from "./character-controls.mjs";
import { originalExpressions } from "./original-expressions.mjs";
import { images, writeArchive } from "./build-character-packs.mjs";
import { loadBodyLibrary } from "../src/main/characters/bodyLibrary.ts";
import { hashFile, parsePackageManifest } from "../src/main/characters/packageArchive.ts";
import { createRuntimeCharacterPackage } from "../src/main/characters/runtimeCharacterPackage.ts";

async function loadSpec() {
  const specPath = process.env.KATARUNE_ORIGINAL_SPEC;
  if (!specPath) throw new Error("请用 KATARUNE_ORIGINAL_SPEC 指定人物配置。");
  if (!isAbsolute(specPath)) throw new Error("请将 KATARUNE_ORIGINAL_SPEC 设为绝对路径。");
  return JSON.parse(await readFile(specPath, "utf8"));
}

const sha = file => hashFile(file, new AbortController().signal);
export async function originalPackage(root, catalogRoot = bodyRoot, specOverride, library, npcController) {
  if (!root || !isAbsolute(root)) throw new Error("请设置 KATARUNE_ORIGINAL_OUTPUT 绝对路径。");
  const spec = specOverride ?? await loadSpec();
  const id = prefabId.parse(spec.id);
  const model = join(root, `${id}.prefab.bundle`);
  const motion = spec.motion ?? JSON.parse(await readFile(new URL("../unity/KataruneAvatar/Assets/Katarune/Resources/OriginalMotion.json", import.meta.url), "utf8"));
  let info = null;
  try { info = JSON.parse(await readFile(model + ".info.json", "utf8")); }
  catch (error) { if (error?.code !== "ENOENT") throw error; }
  let expressions = spec.expressions ?? [];
  if (!spec.expressions && Array.isArray(info?.sources) && info.sources.length > 0) {
    const available = new Set(info.sources);
    expressions = originalExpressions.filter(item => available.has(item.source));
  }
  library ??= await loadBodyLibrary(catalogRoot);
  let interactiveActions, timings;
  if (Array.isArray(info?.auxiliaryActions) && spec.bodyType) {
    const profile = library.profiles.get(spec.bodyType);
    if (profile) {
      const aux = new Set(info.auxiliaryActions);
      const selected = profile.actions
        .filter(a => a.interactive && aux.has(a.key) &&
          (a.playback.kind !== "loop" ||
            ((!a.playback.enter || aux.has(`${a.key}-enter`)) &&
             (!a.playback.exit || aux.has(`${a.key}-exit`)))));
      interactiveActions = selected.map(a => a.key);
      if (npcController) timings = interactionTimings(npcController, spec.modelName, selected);
    }
  }

  const manifest = parsePackageManifest(JSON.stringify({
    formatVersion: 4, name: spec.name, version: spec.version ?? "1.0.0", persona: spec.persona,
    native: {
      packageId: spec.packageId,
      platform: "StandaloneWindows64",
      modelSha256: await sha(model),
      standingRootY: spec.standingRootY,
      motion,
      ...(interactiveActions !== undefined && { interactiveActions }),
      ...(timings && { interactionTimings: timings }),
    },
    bodyType: spec.bodyType,
    options: spec.options,
    model: "avatar/model.prefab.bundle",
    portrait: "avatar/portrait.png",
    thumbnail: "avatar/thumbnail.png",
    entrance: spec.entrance,
    idle: { variations: spec.idleVariations ?? [] },
    expressions,
    aiExpressions: spec.aiExpressions ?? expressions.map(item => item.key),
    actions: (spec.actions ?? []).map(({ key, name, description }) => ({
      key, name, description,
      playback: { kind: "oneShot", motion: `actions/${key}.bundle`, blendSeconds: 0.2 },
    })),
  }));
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
  const { manifest, runtime, files, id } = await originalPackage(root, bodyRoot, spec);
  const staging = await mkdtemp(join(root, "release-"));
  try {
    const { portrait, thumbnail } = await images(runtime, staging);
    files.set(manifest.portrait, portrait);
    files.set(manifest.thumbnail, thumbnail);
    await writeArchive(manifest, file => files.get(file), join(root, `${id}.zip`));
  } finally {
    await rm(staging, { recursive: true, force: true });
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href)
  await build(process.env.KATARUNE_ORIGINAL_OUTPUT);

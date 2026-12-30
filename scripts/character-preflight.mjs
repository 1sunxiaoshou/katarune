import { readFile } from "node:fs/promises";
import { z } from "zod";
import { hashFile } from "../src/main/characters/packageArchive.ts";
import { withVrmDocument } from "../src/main/characters/vrmMetadata.ts";

const modelInfo = z.object({
  sha256: z.string().length(64),
  sources: z.array(z.string()),
  channels: z.array(z.string()),
  auxiliaryActions: z.array(z.string()).optional(),
});
const index = z.int().nonnegative();
const expression = z.object({
  morphTargetBinds: z.array(z.object({ node: index, index, weight: z.number().min(0).max(1) })).default([]),
  materialColorBinds: z.array(z.object({ material: index })).default([]),
  textureTransformBinds: z.array(z.object({ material: index })).default([]),
});
const group = z.record(z.string(), expression);
const expressions = z.object({ preset: group.optional(), custom: group.optional() });
const automatic = new Set(["aa", "ih", "ou", "ee", "oh", "blink", "blinkLeft", "blinkRight",
  "lookUp", "lookDown", "lookLeft", "lookRight"]);

// Check the VRM Expression's actual mesh/material references without instantiating a Player.
function inspectVrm(doc, errors) {
  const vrm = doc.extensions?.VRMC_vrm;
  if (vrm?.specVersion !== "1.0") throw new Error("模型需要 VRM 1.0（VRMC_vrm）。");
  const { preset = {}, custom = {} } = expressions.parse(vrm.expressions ?? {});
  const sources = [], channels = [];
  for (const [key, entry] of [...Object.entries(preset), ...Object.entries(custom)]) {
    const { morphTargetBinds: shapes, materialColorBinds: colors, textureTransformBinds: textures } = entry;
    if (!shapes.length && !colors.length && !textures.length) continue;
    const badShape = shapes.some(b => {
      const mesh = doc.meshes?.[doc.nodes?.[b.node]?.mesh];
      return !mesh?.primitives?.some(p => p.targets?.[b.index]);
    });
    if (badShape || [...colors, ...textures].some(b => !doc.materials?.[b.material])) {
      errors.push("VRM 表情 " + key + " 引用的网格、形态键或材质不存在。");
      continue;
    }
    if (automatic.has(key) && Object.hasOwn(preset, key)) channels.push(key);
    else if (key !== "neutral" && !/^eyeBlink(Left|Right)$/i.test(key)) sources.push(key);
  }
  return { sources, channels };
}

async function inspectModel(file, errors, infoFile) {
  if (!file.endsWith(".prefab.bundle")) return withVrmDocument(file, doc => inspectVrm(doc, errors));
  const info = modelInfo.parse(JSON.parse(await readFile(infoFile ?? file + ".info.json", "utf8")));
  if (info.sha256 !== await hashFile(file, new AbortController().signal))
    throw new Error("模型与绑定检查数据不一致，请重建该 Prefab。");
  return info;
}

export async function preflight(runtime, errors, infoFile) {
  const { grants, expressions } = runtime;
  const allowed = runtime.actions.filter(a => grants.actions.includes(a.key));
  let sources = [], channels = [], modelSha256;
  try { if (runtime.model) ({ sources, channels, sha256: modelSha256 } = await inspectModel(runtime.model, errors, infoFile)); }
  catch (error) { errors.push("模型检查失败 " + error.message); }
  const used = new Set();
  const bindings = expressions.map(({ key, source }) => {
    const matched = sources.filter(name => name === source).length === 1 && !used.has(source);
    if (!matched) errors.push("表情 " + key + " 的来源缺失、重复或不可用 " + source);
    used.add(source);
    return { key, source, matched };
  });
  return {
    ok: !errors.length, errors, bindings, channels, sources,
    ...(modelSha256 && { modelSha256 }),
    ai: errors.length ? null : {
      actions: allowed.filter(a => a.playback.kind !== "performance").map(a => a.key),
      performances: allowed.filter(a => a.playback.kind === "performance").map(a => a.key),
      expressions: grants.expressions,
    },
  };
}

import { readFile } from "node:fs/promises";
import { resolve, join } from "node:path";
import { z } from "zod";
import { loadDefaultRuntimePackage } from "../tests/runtimePackage.mjs";
import { characterCapabilitiesSchema, actionKeySchema, packageText } from "../src/shared/characterCapabilities.ts";

// Developer fixtures built by NativeCharacterBuilder. No renderer-provided paths.
const ids = z.enum(["marionette", "columbina", "klee"]);
export const prefabId = z.union([ids, z.literal("default")]);

export async function loadPrefabCharacter(id) {
  prefabId.parse(id);
  const runtime = id === "default"
    ? (await loadDefaultRuntimePackage(resolve("resources/characters/default-package"))).runtime
    : await loadNativeCharacter(id);
  const folder = resolve(".test-dist/character-prefabs");
  const data = z.object({
    model: z.literal(id + ".prefab.bundle"),
    useCapabilities: z.boolean(),
    capabilities: characterCapabilitiesSchema.optional(),
    actions: z.array(z.object({
      key: actionKeySchema, name: packageText(80), description: z.union([z.literal(""), packageText(1000, true)]),
      playback: z.object({ kind: z.enum(["oneShot", "loop", "performance"]) }),
    })).max(256),
  }).parse(JSON.parse(await readFile(join(folder, id, "manifest.json"), "utf8")));
  if (data.useCapabilities !== Boolean(data.capabilities)) throw new Error("人物能力声明缺失或冲突。");
  const metadata = new Map(data.actions.map(a => [a.key, a]));
  if (metadata.size !== data.actions.length || metadata.size !== runtime.actions.length)
    throw new Error("人物动作清单不一致，请重新构建。");
  // Never accept playback paths, action IDs or a replacement model from metadata.
  const actions = runtime.actions.map(action => {
    const item = metadata.get(action.key);
    if (!item || item.playback.kind !== action.playback.kind) throw new Error("动作类型或标识已变更。");
    return { ...action, name: item.name, description: item.description };
  });
  return { ...runtime, actions, model: join(folder, data.model), useCapabilities: data.useCapabilities,
    capabilities: data.capabilities };
}
const clip = z.object({
  id: z.string().uuid(),
  name: z.string(),
  key: z.string().regex(/^[a-z-]+$/),
  playback: z.object({
    kind: z.enum(["oneShot", "loop"]),
    motion: z.string().regex(/^(lady|girl|loli|marionette|columbina|klee)\/[a-z-]+\.bundle$/),
    blendSeconds: z.number().min(0).max(2),
    layer: z.literal("body"),
  }),
});
const manifest = z.object({
  formatVersion: z.literal(3), id: ids, version: z.string(),
  model: z.string(), body: z.object({}).passthrough(),
  actions: z.array(clip).min(1).max(256), idle: z.object({ base: z.string().uuid() }),
});

export async function loadNativeCharacter(id) {
  ids.parse(id);
  const folder = resolve(".test-dist/native-characters");
  const data = manifest.parse(JSON.parse(await readFile(join(folder, id + ".json"), "utf8")));
  if (data.id !== id || data.model !== id + ".prefab.bundle") throw new Error("Prefab 人物包标识不匹配");
  data.model = join(folder, data.model);
  const body = id === "klee" ? "loli" : "girl";
  for (const { key, playback } of data.actions) {
    if (playback.motion !== body + "/" + key + ".bundle" && playback.motion !== id + "/" + key + ".bundle") {
      throw new Error("动作与人物或体型不匹配 " + key);
    }
    playback.motion = join(folder, playback.motion);
  }
  return data;
}

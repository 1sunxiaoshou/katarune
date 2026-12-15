import { readFile } from "node:fs/promises";
import { resolve, join } from "node:path";
import { z } from "zod";
import { loadDefaultRuntimePackage } from "../tests/runtimePackage.mjs";

// Developer fixtures built by NativeCharacterBuilder. No renderer-provided paths.
const ids = z.enum(["marionette", "columbina", "klee"]);
export const prefabId = z.union([ids, z.literal("default")]);

export async function loadPrefabCharacter(id) {
  prefabId.parse(id);
  const runtime = id === "default"
    ? (await loadDefaultRuntimePackage(resolve("resources/characters/default-package"))).runtime
    : await loadNativeCharacter(id);
  return { ...runtime, model: resolve(".test-dist/character-prefabs", id + ".prefab.bundle") };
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

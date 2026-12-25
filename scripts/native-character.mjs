import { readFile } from "node:fs/promises";
import { resolve, join } from "node:path";
import { bodyProfileSchema } from "../src/shared/characterPackages.ts";
import { z } from "zod";
import { loadDefaultRuntimePackage } from "./load-default-package.mjs";
import { characterDeclarationFields, validateWhitelist, actionKeySchema, packageText } from "../src/shared/characterCapabilities.ts";

// Developer fixtures built by NativeCharacterBuilder. No renderer-provided paths.
export const prefabId = z.string().regex(/^[a-z][a-z0-9-]{0,39}$/);

export async function loadPrefabCharacter(id) {
  prefabId.parse(id);
  const runtime = id === "default"
    ? (await loadDefaultRuntimePackage(resolve("resources/characters/default-package"))).runtime
    : await loadNativeCharacter(id);
  return { ...runtime, model: resolve(".test-dist/character-prefabs", id + ".prefab.bundle") };
}
const clip = z.object({
  id: z.string().uuid(),
  name: packageText(80),
  description: z.union([z.literal(""), packageText(1000, true)]).default(""),
  key: actionKeySchema,
  playback: z.object({
    kind: z.enum(["oneShot", "loop"]),
    motion: z.string().regex(/^[a-z][a-z0-9-]{0,39}\/[a-z0-9-]+\.bundle$/),
    blendSeconds: z.number().min(0).max(2),
    layer: z.literal("body"),
  }),
});
const manifest = z.strictObject({
  descriptorVersion: z.literal(1), id: prefabId, bodyType: z.enum(["girl", "lady", "loli"]), version: z.string(),
  model: z.string(), body: bodyProfileSchema, prefab: z.boolean().optional(),
  entrance: z.union([z.uuid(), z.literal("")]).optional(),
  actions: z.array(clip).min(1).max(256),
  expressions: characterDeclarationFields.expressions, grants: characterDeclarationFields.aiWhitelist,
  bindings: z.array(z.never()).optional(),
  idle: z.object({ base: z.string().uuid(), variations: z.array(z.uuid()).max(32).default([]) }),
}).superRefine((data, context) => {
  const idle = new Set([data.idle.base, ...data.idle.variations]);
  if (data.entrance) {
    if (idle.has(data.entrance) || !data.actions.some(a => a.id === data.entrance && a.playback.kind === "oneShot"))
      context.addIssue({ code: "custom", path: ["entrance"], message: "入场动作无效。" });
    idle.add(data.entrance);
  }
  validateWhitelist({ expressions: data.expressions, aiWhitelist: data.grants }, new Set(data.actions.filter(a => !idle.has(a.id)).map(a => a.key)), context);
});

export async function loadNativeCharacter(id, folder = resolve(".test-dist/native-characters")) {
  prefabId.parse(id);
  const data = manifest.parse(JSON.parse(await readFile(join(folder, id + ".json"), "utf8")));
  if (data.id !== id || data.model !== id + ".prefab.bundle") throw new Error("Prefab 人物包标识不匹配");
  if (new Set(data.actions.map(a => a.key)).size !== data.actions.length ||
      new Set(data.actions.map(a => a.id)).size !== data.actions.length ||
      !data.actions.some(a => a.id === data.idle.base && a.playback.kind === "loop") ||
      data.idle.variations.some(id => !data.actions.some(a => a.id === id && a.playback.kind === "oneShot")))
    throw new Error("动作标识或待机无效。");
  data.model = join(folder, data.model);
  data.prefab = true;
  if (!data.entrance) delete data.entrance;
  const body = data.bodyType;
  for (const { key, playback } of data.actions) {
    if (playback.motion !== body + "/" + key + ".bundle" && playback.motion !== id + "/" + key + ".bundle") {
      throw new Error("动作与人物或体型不匹配 " + key);
    }
    playback.motion = join(folder, playback.motion);
  }
  return data;
}

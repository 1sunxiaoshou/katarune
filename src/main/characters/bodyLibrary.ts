import { createHash } from "node:crypto";
import { existsSync } from "node:fs";
import { lstat, readFile, realpath } from "node:fs/promises";
import { join, relative, isAbsolute, sep } from "node:path";
import { z } from "zod";
import {
  bodyProfileSchema, bodyTypeSchema, characterPackageManifestSchema, packageActionSchema, validateBodyProfile,
  type BodyType, type CharacterPackage, type CharacterPackageManifest,
} from "../../shared/characterPackages.ts";
import { parseUniqueJson } from "./packageArchive.ts";

const clipSchema = packageActionSchema.extend({
  id: z.uuid(),
  sha256: z.string().regex(/^[0-9a-f]{64}$/),
}).refine(({ playback: p }) => p.kind !== "performance" && (!p.layer || p.layer === "body") &&
  p.blending !== "additive" && !p.reference && p.motion.endsWith(".bundle") &&
  !(p.kind === "loop" && (p.enter || p.exit)), "体型动作须为全身单片段。");

const profileSchema = z.strictObject({
  bodyType: bodyTypeSchema,
  body: bodyProfileSchema,
  actions: z.array(clipSchema).min(1).max(256),
}).superRefine((profile, context) => {
  validateBodyProfile(profile.body, new Map(profile.actions.map(a => [a.key, a])), "idle", false, context);
});
type Profile = z.infer<typeof profileSchema>;
export type BodyLibrary = { root: string; profiles: ReadonlyMap<BodyType, Profile> };

export const bodyCatalogSchema = z.strictObject({
  formatVersion: z.literal(1),
  platform: z.literal("StandaloneWindows64"),
  version: z.string().regex(/^\d+\.\d+\.\d+$/),
  profiles: z.array(profileSchema).min(1).max(bodyTypeSchema.options.length),
}).superRefine((catalog, context) => {
  const types = new Set<BodyType>();
  for (const [i, profile] of catalog.profiles.entries()) {
    const keys = new Map(profile.actions.map(a => [a.key, a.playback.kind]));
    if (types.has(profile.bodyType) || keys.size !== profile.actions.length ||
        new Set(profile.actions.map(a => a.id)).size !== keys.size ||
        keys.get("idle") !== "loop" || profile.body.walk?.action !== "walk" || keys.get("walk") !== "loop")
      context.addIssue({ code: "custom", path: ["profiles", i], message: "体型重复、动作标识冲突或缺少基础待机与行走。" });
    types.add(profile.bodyType);
  }
});

// Read a single immutable snapshot per app session. The updater publishes its
// index last and never overwrites an in-use clip with different content.
export async function readBodyCatalog(directory: string) {
  const root = await realpath(directory);
  async function read(file: string, limit: number) {
    const path = join(root, file);
    const info = await lstat(path);
    const local = relative(root, await realpath(path));
    if (!info.isFile() || !info.size || info.size > limit || isAbsolute(local) ||
        local === ".." || local.startsWith(".." + sep)) throw new Error("基础动作资源路径或大小无效。");
    return readFile(path);
  }
  const catalog = bodyCatalogSchema.parse(parseUniqueJson(
    new TextDecoder("utf-8", { fatal: true }).decode(await read("manifest.json", 1024 ** 2))));
  const checked = new Map<string, string>();
  for (const profile of catalog.profiles) {
    for (const action of profile.actions) {
      const file = action.playback.motion;
      if (checked.get(file) === action.sha256) continue;
      const bytes = await read(file, 128 * 1024 ** 2);
      if (!bytes.subarray(0, 8).equals(Buffer.from("UnityFS\0")) ||
          createHash("sha256").update(bytes).digest("hex") !== action.sha256)
        throw new Error("基础动作文件损坏：" + profile.bodyType + "/" + action.key);
      checked.set(file, action.sha256);
    }
  }
  return catalog;
}

export async function loadBodyLibrary(directory: string): Promise<BodyLibrary> {
  const current = join(directory, "current");
  const root = existsSync(join(current, "manifest.json")) ? current : join(directory, "stock");
  const catalog = await readBodyCatalog(root);
  return { root, profiles: new Map(catalog.profiles.map(p => [p.bodyType, p])) };
}

export function resolveBody(
  pack: Pick<CharacterPackage, "manifest" | "actions">,
  library: BodyLibrary | undefined,
) {
  const { manifest, actions } = pack;
  if (!manifest.bodyType) return { manifest, inherited: [], programActionIds: undefined };
  const profile = library?.profiles.get(manifest.bodyType);
  if (!library || !profile) throw new Error("应用缺少对应的体型基础动作：" + manifest.bodyType);
  const own = new Map(actions.map(a => [a.key, a]));
  const ids = new Set(actions.map(a => a.id));
  const inherited: CharacterPackage["actions"] = [];
  for (const { sha256: _, ...action } of profile.actions) {
    const replacement = own.get(action.key);
    if (replacement) {
      const p = replacement.playback;
      if (p.kind === "performance" || p.kind !== action.playback.kind || (p.layer ?? "body") !== "body" ||
          (p.kind === "loop" && (p.enter || p.exit)) || p.blending === "additive" || !!p.reference ||
          manifest.aiWhitelist.actions.includes(action.key) || Object.values(manifest.bindings ?? {}).includes(action.key) ||
          manifest.entrance === action.key || manifest.idle?.variations?.includes(action.key))
        throw new Error("人物专属替换须匹配原动作类型，且仅供程序调度：" + action.key);
      continue;
    }
    if (ids.has(action.id)) throw new Error("基础动作与人物动作 ID 冲突。");
    inherited.push(action);
  }
  const { bodyType: _type, native: _release, ...original } = manifest;
  const body = { ...profile.body, ...original.body };
  if (manifest.native?.standingRootY !== undefined) body.standingRootY = manifest.native.standingRootY;
  const idle = { base: "idle", ...original.idle };
  // Minimize the non-local validation surface. Reuse all v3 reference and
  // grounding checks after expansion, with no deferred references remaining.
  const merged: CharacterPackageManifest = characterPackageManifestSchema.parse({
    ...original, body, idle,
    actions: [...original.actions, ...inherited.map(({ id: _, ...a }) => a)],
  });
  const programActionIds = profile.actions.map(a => own.get(a.key)?.id ?? a.id);
  return { manifest: merged, programActionIds, inherited: inherited.map(a => ({
    ...a, playback: { ...a.playback, motion: join(library.root, a.playback.motion) },
  })) };
}

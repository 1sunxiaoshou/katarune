import { createHash } from "node:crypto";
import { lstat, readFile, realpath } from "node:fs/promises";
import { join, relative, isAbsolute, sep } from "node:path";
import { z } from "zod";
import {
  bodyProfileSchema, bodyTypeSchema, characterPackageManifestSchema, packageActionSchema, validateBodyProfile,
  type BodyType, type CharacterPackage, type CharacterPackageManifest,
} from "../../shared/characterPackages.ts";
import { parseUniqueJson } from "./packageArchive.ts";

const digest = z.string().regex(/^[0-9a-f]{64}$/);
const clipSchema = packageActionSchema.extend({
  id: z.uuid(),
  interactive: z.literal(true).optional(),
  sha256: digest,
  enterSha256: digest.optional(),
  exitSha256: digest.optional(),
}).refine(({ playback: p, interactive, enterSha256, exitSha256 }) => {
  if (p.kind === "performance" || p.reference || !p.motion.endsWith(".bundle")) return false;
  const enter = p.kind === "loop" ? p.enter : undefined;
  const exit = p.kind === "loop" ? p.exit : undefined;
  if (!!enter !== !!enterSha256 || !!exit !== !!exitSha256) return false;
  if (interactive) return (!enter || enter.endsWith(".bundle")) && (!exit || exit.endsWith(".bundle"));
  return (!p.layer || p.layer === "body") && p.blending !== "additive" && !enter && !exit;
}, "体型动作的播放类型、片段或摘要无效。");

export function bodyClips(action: z.infer<typeof clipSchema>) {
  const clips = [{ phase: "motion", file: action.playback.motion, sha256: action.sha256 }];
  const p = action.playback;
  if (p.kind === "loop") {
    if (p.enter && action.enterSha256) clips.push({ phase: "enter", file: p.enter, sha256: action.enterSha256 });
    if (p.exit && action.exitSha256) clips.push({ phase: "exit", file: p.exit, sha256: action.exitSha256 });
  }
  return clips;
}

const profileSchema = z.strictObject({
  bodyType: bodyTypeSchema,
  body: bodyProfileSchema,
  actions: z.array(clipSchema).min(1).max(256),
}).superRefine((profile, context) => {
  validateBodyProfile(profile.body, new Map(profile.actions.filter(a => !a.interactive).map(a => [a.key, a])), "idle", false, context);
});
type Profile = z.infer<typeof profileSchema>;
export type BodyLibrary = {
  root: string;
  profiles: ReadonlyMap<BodyType, Profile>;
  bundleHashes: ReadonlyMap<string, string>;
};

export const bodyCatalogSchema = z.strictObject({
  formatVersion: z.literal(1),
  platform: z.literal("StandaloneWindows64"),
  version: z.string().regex(/^\d+\.\d+\.\d+$/),
  profiles: z.array(profileSchema).min(1).max(bodyTypeSchema.options.length),
}).superRefine((catalog, context) => {
  const types = new Set<BodyType>();
  for (const [i, profile] of catalog.profiles.entries()) {
    const keys = new Map(profile.actions.map(a => [a.key, a.interactive ? "interactive" : a.playback.kind]));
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
  return (await readVerifiedCatalog(directory)).catalog;
}

async function readVerifiedCatalog(directory: string) {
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
    for (const action of profile.actions) for (const { file, sha256 } of bodyClips(action)) {
      if (checked.get(file) === sha256) continue;
      const bytes = await read(file, 128 * 1024 ** 2);
      if (!bytes.subarray(0, 8).equals(Buffer.from("UnityFS\0")) ||
          createHash("sha256").update(bytes).digest("hex") !== sha256)
        throw new Error("基础动作文件损坏：" + profile.bodyType + "/" + action.key);
      checked.set(file, sha256);
    }
  }
  return { catalog, bundleHashes: checked };
}

export async function loadBodyLibrary(root: string): Promise<BodyLibrary> {
  const { catalog, bundleHashes } = await readVerifiedCatalog(root);
  return { root, bundleHashes, profiles: new Map(catalog.profiles.map(p => [p.bodyType, p])) };
}

// Keys consumed by the world locomotion graph and movement transitions.
// New clips stay in the catalog until the player has a controller for them.
const controlKeys = new Set([
  "idle", "walk", "run", "sprint", "run-start", "sprint-start", "run-to-walk", "sprint-to-run",
  "turn-left", "turn-right", "walk-stop-left", "walk-stop-right", "run-stop-left", "run-stop-right",
  "sprint-stop-left", "sprint-stop-right", "jump", "jump-walk", "jump-run", "jump-sprint", "fall-loop",
  "crouch-walk", "crouch-idle", "crouch-up", "land-low", "land-high", "land-run", "land-sprint", "roll", "dash", "walk-rise", "walk-descent",
  "run-rise", "run-descent", "walk-uphill", "walk-downhill", "run-uphill", "run-downhill",
]);

export function bodyActionUsage(action: Profile["actions"][number]) {
  return action.interactive ? "interactive" : controlKeys.has(action.key) ? "control" : "unused";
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
  const body = { ...profile.body, ...manifest.body };
  const required = new Set([manifest.idle?.base, body.walk?.action,
    ...(body.gaits ?? []).map(g => g.action), ...(body.grounding?.poses ?? []).map(p => p.action)]);
  const allowedInteractive = manifest.native?.interactiveActions ? new Set(manifest.native.interactiveActions) : undefined;
  const active = profile.actions.filter(a => {
    const usage = bodyActionUsage(a);
    if (usage === "interactive") return !allowedInteractive || allowedInteractive.has(a.key);
    return usage !== "unused" || required.has(a.key);
  });
  for (const { id, key, name, description, playback, interactive } of active) {
    const action = { id, key, name, description, playback };
    const replacement = own.get(action.key);
    if (replacement) {
      if (interactive) continue;
      const p = replacement.playback;
      if (p.kind === "performance" || p.kind !== action.playback.kind || (p.layer ?? "body") !== "body" ||
          (p.kind === "loop" && (p.enter || p.exit)) || p.blending === "additive" || !!p.reference ||
          Object.values(manifest.bindings ?? {}).includes(action.key) ||
          manifest.entrance === action.key || manifest.idle?.variations?.includes(action.key))
        throw new Error("人物专属替换须匹配原动作类型，且仅供程序调度：" + action.key);
      continue;
    }
    if (ids.has(action.id)) throw new Error("基础动作与人物动作 ID 冲突。");
    inherited.push(action);
  }
  const { bodyType: _type, native: _release, options: _options, ...original } = manifest;
  if (manifest.native?.standingRootY !== undefined) body.standingRootY = manifest.native.standingRootY;
  const idle = { base: "idle", ...original.idle };
  // Minimize the non-local validation surface. Reuse all v3 reference and
  // grounding checks after expansion, with no deferred references remaining.
  const merged: CharacterPackageManifest = characterPackageManifestSchema.parse({
    ...original, body, idle,
    actions: [...original.actions, ...inherited.map(({ id: _, ...a }) => a)],
  });
  const programActionIds = active.filter(a => !a.interactive).map(a => own.get(a.key)?.id ?? a.id);
  return { manifest: merged, programActionIds, inherited };
}

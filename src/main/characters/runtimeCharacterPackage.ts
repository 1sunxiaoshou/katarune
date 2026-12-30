import { join } from "node:path";
import { resolveBody, type BodyLibrary } from "./bodyLibrary.ts";
import { OperationRejected } from "../diagnostics/operationRejected.ts";
import type {
  ActionPlayback,
  CharacterPackage,
  RuntimeCharacterPackage,
  RuntimeBundleHashes,
} from "../../shared/characterPackages";

type PackageContents = Pick<CharacterPackage, "id" | "manifest" | "actions">;
type ResolvePath = (path: string) => string;

export interface RuntimeAssemblyAction {
  id: string;
  key: string;
  name: string;
  description: string;
  playback: ActionPlayback;
  resolvePath: ResolvePath;
  bundleHashes?: ReadonlyMap<string, string>;
}

export function disambiguateActionKey(
  baseKey: string,
  actionId: string,
  usedKeys: Set<string>,
): string {
  const normalizedBase = /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(baseKey)
    ? baseKey.slice(0, 80).replace(/-+$/, "") || "action"
    : "action";
  if (!usedKeys.has(normalizedBase)) {
    usedKeys.add(normalizedBase);
    return normalizedBase;
  }
  const suffix =
    actionId.replace(/[^a-z0-9]/gi, "").toLowerCase().slice(0, 6) || "item";
  const maxHeadLength = Math.max(1, 80 - 1 - suffix.length);
  const head = normalizedBase.slice(0, maxHeadLength).replace(/-+$/, "") || "a";
  let candidate = `${head}-${suffix}`;
  let counter = 2;
  while (usedKeys.has(candidate)) {
    const tail = `${suffix}-${counter}`;
    const trimmedHead =
      normalizedBase
        .slice(0, Math.max(1, 80 - 1 - tail.length))
        .replace(/-+$/, "") || "a";
    candidate = `${trimmedHead}-${tail}`;
    counter++;
  }
  usedKeys.add(candidate);
  return candidate;
}

export const ACTION_BLEND_SECONDS = 0.2;

export function resolvePlayback(
  playback: ActionPlayback, resolvePath: ResolvePath, control = false,
  bundleHashes?: ReadonlyMap<string, string>,
): ActionPlayback & RuntimeBundleHashes {
  const hashes: RuntimeBundleHashes = {};
  if (bundleHashes) {
    const phases = ["motion", "enter", "exit", "reference"] as const;
    const files: Partial<Record<typeof phases[number], string | undefined>> = playback;
    for (const phase of phases) {
      const file = files[phase];
      const hash = file && bundleHashes.get(file);
      if (hash) hashes[`${phase}Sha256`] = hash;
    }
  }
  const layer = playback.layer ?? "body";
  const common = {
    ...hashes,
    motion: resolvePath(playback.motion),
    layer,
    blending: playback.blending ?? (layer === "head" ? "additive" : "override"),
    blendSeconds: control ? playback.blendSeconds ?? ACTION_BLEND_SECONDS : ACTION_BLEND_SECONDS,
  } as const;

  if (playback.kind === "performance") {
    const camera = playback.camera;
    return {
      ...playback,
      ...common,
      layer: "body",
      blending: "override",
      ...(playback.audio ? { audio: resolvePath(playback.audio) } : {}),
      ...(playback.subtitles ? { subtitles: resolvePath(playback.subtitles) } : {}),
      ...(camera?.kind === "track" ? { camera: { ...camera, file: resolvePath(camera.file) } } : {}),
    };
  }

  const resolved = { ...playback, ...common };
  if (resolved.reference) resolved.reference = resolvePath(resolved.reference);
  if (resolved.kind === "loop") {
    if (resolved.enter) resolved.enter = resolvePath(resolved.enter);
    if (resolved.exit) resolved.exit = resolvePath(resolved.exit);
  }
  return resolved;
}

// Keep the author's keys (including locomotion conventions) in their own namespace.
export function withSharedActions(
  base: RuntimeCharacterPackage,
  shared: readonly RuntimeAssemblyAction[],
): RuntimeCharacterPackage {
  const actions = [...base.actions];
  const keys = new Set(actions.map(a => a.key));
  const ids = new Set(actions.map(a => a.id));
  const grants = [...base.grants.actions];
  for (const action of shared) {
    if (ids.has(action.id)) throw new OperationRejected("invalid-input", "共享动作标识重复。");
    ids.add(action.id);
    const key = disambiguateActionKey("shared-" + action.id, action.id, keys);
    actions.push({ id: action.id, key, name: action.name, description: action.description,
      playback: resolvePlayback(action.playback, action.resolvePath, false, action.bundleHashes) });
    grants.push(key);
  }
  if (actions.length > 288 || grants.length > 256)
    throw new OperationRejected("operation-not-allowed", "动作数量或 AI 可调用动作已达上限，请先停用其他共享动作。");
  return { ...base, actions, grants: { actions: grants, expressions: base.grants.expressions } };
}

export function createRuntimeCharacterPackage(
  pack: PackageContents,
  resolvePath: ResolvePath,
  library?: BodyLibrary,
  bundleHashes?: ReadonlyMap<string, string>,
): RuntimeCharacterPackage {
  // Untyped VRMs use the default rig without modifying the package manifest.
  const bodyType = pack.manifest.bodyType ?? (library && pack.manifest.model.toLowerCase().endsWith(".vrm") ? "girl" : undefined);
  const { manifest, inherited, programActionIds } = resolveBody(
    { ...pack, manifest: { ...pack.manifest, bodyType } }, library,
  );
  const controlIds = new Set(programActionIds);
  const controlKeys = new Set([manifest.idle?.base, manifest.body?.walk?.action,
    ...(manifest.body?.gaits ?? []).map(gait => gait.action)]);
  for (const action of pack.actions) if (controlKeys.has(action.key)) controlIds.add(action.id);
  const actions: RuntimeCharacterPackage["actions"] = pack.actions.map(action => ({
    ...action,
    playback: resolvePlayback(action.playback, resolvePath, controlIds.has(action.id), bundleHashes),
  }));

  if (library) {
    for (const action of inherited) {
      const playback = resolvePlayback(action.playback, path => join(library.root, path), controlIds.has(action.id), library.bundleHashes);
      const interaction = !controlIds.has(action.id) && pack.manifest.native?.interactionTimings?.[action.key];
      if (interaction && ((interaction.loopAt !== undefined) !== (playback.kind === "loop") ||
          (playback.kind === "loop" && (!playback.enter || !playback.exit))))
        throw new Error("互动过渡与体型动作不匹配 " + action.key);
      actions.push({ ...action, playback: interaction ? { ...playback, interaction } : playback });
    }
  }

  const actionId = (key: string) => {
    const action = actions.find(action => action.key === key);
    if (!action) throw new Error("角色包动作引用已损坏。");
    return action.id;
  };

  const variations = manifest.idle?.variations?.map(actionId);
  const model = resolvePath(manifest.model);
  const base = manifest.idle?.base ? actionId(manifest.idle.base) : undefined;
  const bindings: RuntimeCharacterPackage["bindings"] = [];
  for (const [role, key] of Object.entries(manifest.bindings ?? {})) {
    if (key !== undefined) bindings.push({ role, actionId: actionId(key) });
  }
  return {
    descriptorVersion: 1,
    id: pack.id,
    version: manifest.version,
    model,
    ...(pack.manifest.options?.length
      ? { options: pack.manifest.options.map(o => ({ key: o.key, value: String(o.default) })) } : {}),
    ...(manifest.model.endsWith(".prefab.bundle") ? { prefab: true } : {}),
    ...(bodyType ? { bodyType } : {}),
    // resolveBody removes the release metadata. Send the validated package's own
    // motion table as JSON so Unity can preserve optional fields and reject unknowns.
    ...(pack.manifest.native?.motion ? { originalMotionJson: JSON.stringify(pack.manifest.native.motion) } : {}),
    ...(manifest.entrance ? { entrance: actionId(manifest.entrance) } : {}),
    programActionIds: [...controlIds],
    expressions: manifest.expressions,
    grants: {
      actions: actions.filter(a => !controlIds.has(a.id)).map(a => a.key),
      expressions: manifest.aiExpressions,
    },
    ...(manifest.body ? { body: manifest.body } : {}),
    actions,
    idle: {
      ...(base ? { base } : {}),
      variations: variations ?? [],
    },
    bindings,
  };
}

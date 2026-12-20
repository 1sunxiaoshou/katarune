import { resolveBody, type BodyLibrary } from "./bodyLibrary.ts";
import type { CharacterActionRole } from "../../shared/characterAssets";
import { OperationRejected } from "../diagnostics/operationRejected.ts";
import type {
  ActionPlayback,
  CharacterPackage,
  RuntimeCharacterPackage,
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

export function resolvePlayback(playback: ActionPlayback, resolvePath: ResolvePath): ActionPlayback {
  const layer = playback.layer ?? "body";
  const common = {
    motion: resolvePath(playback.motion),
    layer,
    blending: playback.blending ?? (layer === "head" ? "additive" : "override"),
    blendSeconds: playback.blendSeconds ?? 0.2,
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
  const grants = [...base.aiWhitelist.actions];
  for (const action of shared) {
    if (ids.has(action.id)) throw new OperationRejected("invalid-input", "共享动作标识重复。");
    ids.add(action.id);
    const key = disambiguateActionKey("shared-" + action.id, action.id, keys);
    actions.push({ id: action.id, key, name: action.name, description: action.description,
      playback: resolvePlayback(action.playback, action.resolvePath) });
    grants.push(key);
  }
  if (actions.length > 288 || grants.length > 256)
    throw new OperationRejected("operation-not-allowed", "动作数量或 AI 可调用动作已达上限，请先停用其他共享动作。");
  return { ...base, actions, aiWhitelist: { actions: grants, expressions: base.aiWhitelist.expressions } };
}

export function assembleCharacterRuntimePackage(input: {
  characterId: string;
  modelId: string;
  modelVersion: string;
  modelPath: string;
  idleBaseAction: RuntimeAssemblyAction | null;
  reservedKeys?: readonly string[];
  mountedActions: readonly {
    action: RuntimeAssemblyAction;
    role: CharacterActionRole;
  }[];
}): RuntimeCharacterPackage {
  const orderedActions: RuntimeAssemblyAction[] = [];
  const seenIds = new Set<string>();

  if (input.idleBaseAction) {
    seenIds.add(input.idleBaseAction.id);
    orderedActions.push(input.idleBaseAction);
  }
  for (const mount of input.mountedActions) {
    if (seenIds.has(mount.action.id)) continue;
    seenIds.add(mount.action.id);
    orderedActions.push(mount.action);
  }

  const usedKeys = new Set(input.reservedKeys);
  const actions: RuntimeCharacterPackage["actions"] = orderedActions.map(
    (action) => ({
      id: action.id,
      key: disambiguateActionKey(action.key, action.id, usedKeys),
      name: action.name,
      description: action.description,
      playback: resolvePlayback(action.playback, action.resolvePath),
    }),
  );

  const variations = input.mountedActions
    .filter(
      (mount) =>
        mount.role === "idleVariation" &&
        mount.action.id !== input.idleBaseAction?.id,
    )
    .map((mount) => mount.action.id);

  return {
    formatVersion: 3,
    id: input.modelId,
    version: input.modelVersion,
    model: input.modelPath,
    expressions: [],
    aiWhitelist: { actions: [], expressions: [] },
    actions,
    idle: {
      ...(input.idleBaseAction ? { base: input.idleBaseAction.id } : {}),
      variations,
    },
    bindings: [],
  };
}

export function createRuntimeCharacterPackage(
  pack: PackageContents,
  resolvePath: ResolvePath,
  library?: BodyLibrary,
): RuntimeCharacterPackage {
  const { manifest, inherited, programActionIds } = resolveBody(pack, library);
  const actions = pack.actions.map(action => ({
    ...action,
    playback: resolvePlayback(action.playback, resolvePath),
  }));

  for (const action of inherited)
    actions.push({ ...action, playback: resolvePlayback(action.playback, path => path) });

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
    formatVersion: 3,
    id: pack.id,
    version: manifest.version,
    model,
    ...(manifest.model.endsWith(".prefab.bundle") ? { prefab: true } : {}),
    ...(pack.manifest.bodyType ? { bodyType: pack.manifest.bodyType } : {}),
    // resolveBody removes the release metadata. Send the validated package's own
    // motion table as JSON so Unity can preserve optional fields and reject unknowns.
    ...(pack.manifest.native?.motion ? { originalMotionJson: JSON.stringify(pack.manifest.native.motion) } : {}),
    ...(manifest.entrance ? { entrance: actionId(manifest.entrance) } : {}),
    ...(programActionIds ? { programActionIds } : {}),
    expressions: manifest.expressions,
    aiWhitelist: manifest.aiWhitelist,
    ...(manifest.body ? { body: manifest.body } : {}),
    actions,
    idle: {
      ...(base ? { base } : {}),
      variations: variations ?? [],
    },
    bindings,
  };
}

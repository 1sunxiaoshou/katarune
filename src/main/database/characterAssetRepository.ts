import { randomUUID } from "node:crypto";
import { and, asc, count, eq, inArray, notExists, or, sql } from "drizzle-orm";
import {
  avatarActionListSchema,
  avatarActionSchema,
  avatarModelListSchema,
  avatarModelSchema,
  characterAssetStateSchema,
  DEFAULT_MODEL_ID,
  type AvatarAction,
  type AvatarModel,
  type CharacterActionRole,
  type CharacterAssetState,
  type UpdateAvatarActionRequest,
} from "../../shared/characterAssets";
import {
  DEFAULT_PACKAGE_ID,
  packageAnimationFiles,
  packageAudioFiles,
  packageCameraFiles,
  packageSubtitleFiles,
  type ActionPlayback,
} from "../../shared/characterPackages";
import {
  assets,
  avatarActionResources,
  avatarActions,
  avatarModels,
  characterActions,
  characterPackages,
  characters,
  messageAssets,
  packageActions,
  packageResources,
} from "./schema";
import type { KataruneDatabase, ReadyAssetRegistration } from "./types";

type DbExecutor = Pick<KataruneDatabase, "select" | "insert" | "update" | "delete">;

export interface StoredAvatarModel extends AvatarModel {
  modelAssetId: string | null;
  builtinPath: string | null;
  sourceHash: string | null;
}

export interface StoredAvatarAction extends AvatarAction {
  defaultRole: "active" | "idleBase" | "idleVariation" | null;
  resources: { path: string; assetId: string }[];
}

export interface CharacterRuntimeInput {
  characterId: string;
  model: StoredAvatarModel;
  idleBaseAction: StoredAvatarAction | null;
  mounts: { action: StoredAvatarAction; role: CharacterActionRole }[];
}

export interface BuiltinActionSeed {
  id: string;
  key: string;
  name: string;
  description: string;
  playback: ActionPlayback;
  defaultRole: "active" | "idleBase" | "idleVariation";
}

export interface RegisterModelInput {
  name: string;
  version: string;
  author: string | null;
  license: string | null;
  modelAssetId: string;
  portraitAssetId: string | null;
  thumbnailAssetId: string | null;
  sourceHash: string | null;
  newAssets?: readonly ReadyAssetRegistration[];
}

export interface RegisterActionInput {
  key: string;
  name: string;
  description: string;
  playback: ActionPlayback;
  sourceLabel: string | null;
  resources: { path: string; assetId: string }[];
  newAssets?: readonly ReadyAssetRegistration[];
  preferredId?: string;
}

export interface ImportCharacterFromPackageDbInput {
  name: string;
  systemPrompt: string;
  sourceHash: string | null;
  model: Omit<RegisterModelInput, "newAssets">;
  actions: {
    key: string;
    name: string;
    description: string;
    playback: ActionPlayback;
    resources: { path: string; assetId: string }[];
    mountRole: "active" | "idleBase" | "idleVariation" | null;
  }[];
  packagePortraitAssetId: string;
  packageThumbnailAssetId: string | null;
  inheritDefaultIdleVariations: boolean;
  newAssets: readonly ReadyAssetRegistration[];
}

export interface ImportActionPackDbInput {
  sourceLabel: string | null;
  mountToCharacterId: string | null;
  actions: {
    key: string;
    name: string;
    description: string;
    playback: ActionPlayback;
    resources: { path: string; assetId: string }[];
  }[];
  newAssets: readonly ReadyAssetRegistration[];
}

export function actionPlaybackResourcePaths(playback: ActionPlayback): string[] {
  const paths = [playback.motion];
  if (playback.kind === "loop") {
    if (playback.enter) paths.push(playback.enter);
    if (playback.exit) paths.push(playback.exit);
  }
  if (playback.kind !== "performance") {
    if (playback.reference) paths.push(playback.reference);
  } else {
    if (playback.audio) paths.push(playback.audio);
    if (playback.subtitles) paths.push(playback.subtitles);
    if (playback.camera?.kind === "track") paths.push(playback.camera.file);
  }
  return [...new Set(paths)];
}

function playbackSignature(
  playback: ActionPlayback,
  pathToAssetId: ReadonlyMap<string, string>,
): string {
  const mapPath = (path: string) => pathToAssetId.get(path) ?? path;
  const layer = playback.layer ?? "body";
  const blending = playback.blending ?? (layer === "head" ? "additive" : "override");
  const blendSeconds = playback.blendSeconds ?? 0.2;
  if (playback.kind === "performance") {
    return JSON.stringify({
      kind: "performance",
      motion: mapPath(playback.motion),
      audio: playback.audio ? mapPath(playback.audio) : null,
      subtitles: playback.subtitles ? mapPath(playback.subtitles) : null,
      camera: playback.camera
        ? playback.camera.kind === "track"
          ? { ...playback.camera, file: mapPath(playback.camera.file) }
          : playback.camera
        : null,
      blendSeconds,
    });
  }
  if (playback.kind === "loop") {
    return JSON.stringify({
      kind: "loop",
      motion: mapPath(playback.motion),
      enter: playback.enter ? mapPath(playback.enter) : null,
      exit: playback.exit ? mapPath(playback.exit) : null,
      reference: playback.reference ? mapPath(playback.reference) : null,
      layer,
      blending,
      blendSeconds,
    });
  }
  return JSON.stringify({
    kind: "oneShot",
    motion: mapPath(playback.motion),
    reference: playback.reference ? mapPath(playback.reference) : null,
    layer,
    blending,
    blendSeconds,
  });
}

export function deleteUnreferencedAssets(
  tx: DbExecutor,
  candidateIds: readonly (string | null | undefined)[],
): string[] {
  const uniqueIds = [...new Set(candidateIds.filter((id): id is string => Boolean(id)))];
  const removed: string[] = [];
  for (const id of uniqueIds) {
    const result = tx
      .delete(assets)
      .where(
        and(
          eq(assets.id, id),
          notExists(tx.select().from(packageResources).where(eq(packageResources.assetId, assets.id))),
          notExists(tx.select().from(characterPackages).where(eq(characterPackages.portraitAssetId, assets.id))),
          notExists(tx.select().from(characterPackages).where(eq(characterPackages.thumbnailAssetId, assets.id))),
          notExists(tx.select().from(characters).where(eq(characters.portraitAssetId, assets.id))),
          notExists(tx.select().from(characters).where(eq(characters.customPortraitAssetId, assets.id))),
          notExists(tx.select().from(characters).where(eq(characters.customThumbnailAssetId, assets.id))),
          notExists(tx.select().from(avatarModels).where(eq(avatarModels.modelAssetId, assets.id))),
          notExists(tx.select().from(avatarModels).where(eq(avatarModels.portraitAssetId, assets.id))),
          notExists(tx.select().from(avatarModels).where(eq(avatarModels.thumbnailAssetId, assets.id))),
          notExists(tx.select().from(avatarActionResources).where(eq(avatarActionResources.assetId, assets.id))),
          notExists(tx.select().from(messageAssets).where(eq(messageAssets.assetId, assets.id))),
        ),
      )
      .run();
    if (result.changes > 0) removed.push(id);
  }
  return removed;
}

export function insertReadyAssets(
  tx: DbExecutor,
  newAssets: readonly ReadyAssetRegistration[],
  now: Date,
): void {
  for (const asset of newAssets) {
    tx.insert(assets)
      .values({
        ...asset,
        status: "ready",
        createdAt: now,
        updatedAt: now,
      })
      .onConflictDoUpdate({
        target: assets.id,
        set: { ...asset, status: "ready", updatedAt: now },
      })
      .run();
  }
}

function validateIdleBasePlayback(playback: ActionPlayback): void {
  if (
    playback.kind !== "loop" ||
    (playback.layer ?? "body") !== "body" ||
    (playback.blending ?? "override") !== "override" ||
    playback.enter !== undefined ||
    playback.exit !== undefined
  ) {
    throw new Error("基础待机必须为无进退段的全身循环动作。");
  }
}

function validateIdleVariationPlayback(playback: ActionPlayback): void {
  if (
    playback.kind !== "oneShot" ||
    (playback.layer ?? "body") !== "body" ||
    (playback.blending ?? "override") !== "override"
  ) {
    throw new Error("待机变化必须为全身覆盖的单次动作。");
  }
}

export function createCharacterAssetRepository(db: KataruneDatabase) {
  const countActionReferences = (tx: DbExecutor, actionId: string): number => {
    const row = tx
      .select({
        n: sql<number>`count(distinct ${characters.id})`,
      })
      .from(characters)
      .where(
        or(
          eq(characters.idleBaseActionId, actionId),
          sql`exists (select 1 from ${characterActions} where ${characterActions.characterId} = ${characters.id} and ${characterActions.actionId} = ${actionId})`,
        ),
      )
      .get();
    return row?.n ?? 0;
  };

  const fetchModelRow = (tx: DbExecutor, id: string): StoredAvatarModel => {
    const row = tx.select().from(avatarModels).where(eq(avatarModels.id, id)).get();
    if (!row) throw new Error("角色模型不存在。");
    const referenceCount =
      tx
        .select({ n: count() })
        .from(characters)
        .where(eq(characters.modelId, id))
        .get()?.n ?? 0;
    return {
      ...avatarModelSchema.parse({
        id: row.id,
        builtin: row.builtin,
        name: row.name,
        version: row.version,
        author: row.author,
        license: row.license,
        portraitAssetId: row.portraitAssetId,
        thumbnailAssetId: row.thumbnailAssetId,
        referenceCount,
      }),
      modelAssetId: row.modelAssetId,
      builtinPath: row.builtinPath,
      sourceHash: row.sourceHash,
    };
  };

  const fetchActionRow = (tx: DbExecutor, id: string): StoredAvatarAction => {
    const row = tx.select().from(avatarActions).where(eq(avatarActions.id, id)).get();
    if (!row) throw new Error("动作不存在。");
    const resources = tx
      .select({
        path: avatarActionResources.path,
        assetId: avatarActionResources.assetId,
      })
      .from(avatarActionResources)
      .where(eq(avatarActionResources.actionId, id))
      .all();
    return {
      ...avatarActionSchema.parse({
        id: row.id,
        builtin: row.builtin,
        key: row.key,
        name: row.name,
        description: row.description,
        playback: row.playback,
        sourceLabel: row.sourceLabel,
        referenceCount: countActionReferences(tx, id),
      }),
      defaultRole: row.defaultRole,
      resources,
    };
  };

  const registerModelInTx = (
    tx: DbExecutor,
    input: Omit<RegisterModelInput, "newAssets">,
    now: Date,
  ): StoredAvatarModel => {
    const existing = tx
      .select({ id: avatarModels.id })
      .from(avatarModels)
      .where(
        and(
          eq(avatarModels.builtin, false),
          eq(avatarModels.modelAssetId, input.modelAssetId),
        ),
      )
      .get();
    if (existing) {
      return fetchModelRow(tx, existing.id);
    }
    const id = randomUUID();
    tx.insert(avatarModels)
      .values({
        id,
        builtin: false,
        name: input.name,
        version: input.version,
        author: input.author,
        license: input.license,
        modelAssetId: input.modelAssetId,
        builtinPath: null,
        portraitAssetId: input.portraitAssetId,
        thumbnailAssetId: input.thumbnailAssetId,
        sourceHash: input.sourceHash,
        createdAt: now,
        updatedAt: now,
      })
      .run();
    return fetchModelRow(tx, id);
  };

  const registerActionInTx = (
    tx: DbExecutor,
    input: Omit<RegisterActionInput, "newAssets">,
    now: Date,
  ): StoredAvatarAction => {
    const inputMap = new Map(input.resources.map((resource) => [resource.path, resource.assetId]));
    const targetSig = playbackSignature(input.playback, inputMap);
    const candidates = tx
      .select()
      .from(avatarActions)
      .where(and(eq(avatarActions.builtin, false), eq(avatarActions.key, input.key)))
      .all();
    for (const candidate of candidates) {
      const candidateResources = tx
        .select({
          path: avatarActionResources.path,
          assetId: avatarActionResources.assetId,
        })
        .from(avatarActionResources)
        .where(eq(avatarActionResources.actionId, candidate.id))
        .all();
      const candidateMap = new Map(
        candidateResources.map((resource) => [resource.path, resource.assetId]),
      );
      if (playbackSignature(candidate.playback, candidateMap) === targetSig) {
        return fetchActionRow(tx, candidate.id);
      }
    }
    const id = input.preferredId && !tx.select({ id: avatarActions.id }).from(avatarActions).where(eq(avatarActions.id, input.preferredId)).get()
      ? input.preferredId
      : randomUUID();
    tx.insert(avatarActions)
      .values({
        id,
        builtin: false,
        key: input.key,
        name: input.name,
        description: input.description,
        playback: input.playback,
        sourceLabel: input.sourceLabel,
        defaultRole: null,
        createdAt: now,
        updatedAt: now,
      })
      .run();
    for (const resource of input.resources) {
      tx.insert(avatarActionResources)
        .values({
          actionId: id,
          path: resource.path,
          assetId: resource.assetId,
        })
        .run();
    }
    return fetchActionRow(tx, id);
  };

  const getCharacterStateInTx = (tx: DbExecutor, characterId: string): CharacterAssetState => {
    const character = tx
      .select()
      .from(characters)
      .where(eq(characters.id, characterId))
      .get();
    if (!character) throw new Error(`Character "${characterId}" was not found.`);
    const mounts = tx
      .select({
        actionId: characterActions.actionId,
        role: characterActions.role,
      })
      .from(characterActions)
      .where(eq(characterActions.characterId, characterId))
      .all();
    return characterAssetStateSchema.parse({
      characterId: character.id,
      modelId: character.modelId,
      customPortraitAssetId: character.customPortraitAssetId,
      customThumbnailAssetId: character.customThumbnailAssetId,
      idleBaseActionId: character.idleBaseActionId,
      mounts,
    });
  };

  const mountBuiltinDefaultsOnCharacter = (tx: DbExecutor, characterId: string): void => {
    const builtins = tx
      .select()
      .from(avatarActions)
      .where(eq(avatarActions.builtin, true))
      .all();
    const idleBase = builtins.find((action) => action.defaultRole === "idleBase");
    tx.update(characters)
      .set({
        modelId: DEFAULT_MODEL_ID,
        idleBaseActionId: idleBase?.id ?? null,
        actionsInitialized: true,
      })
      .where(eq(characters.id, characterId))
      .run();
    for (const action of builtins) {
      if (action.defaultRole === "idleBase") continue;
      tx.insert(characterActions)
        .values({
          characterId,
          actionId: action.id,
          role: action.defaultRole === "idleVariation" ? "idleVariation" : "active",
        })
        .onConflictDoNothing()
        .run();
    }
  };

  return {
    listAvatarModels: (): AvatarModel[] => {
      const rows = db
        .select()
        .from(avatarModels)
        .orderBy(asc(avatarModels.createdAt), asc(avatarModels.id))
        .all();
      return avatarModelListSchema.parse(
        rows
          .filter((row) => row.builtin ? row.name.length > 0 : true)
          .map((row) => {
            const { modelAssetId: _m, builtinPath: _b, sourceHash: _s, ...model } = fetchModelRow(
              db,
              row.id,
            );
            return model;
          }),
      );
    },

    fetchAvatarModel: (id: string): StoredAvatarModel => fetchModelRow(db, id),

    upsertBuiltinAvatarModel: (input: {
      name: string;
      version: string;
      author: string | null;
      license: string | null;
      builtinPath: string;
      portraitAssetId: string;
      thumbnailAssetId: string | null;
      newAssets: readonly ReadyAssetRegistration[];
    }): StoredAvatarModel => {
      db.transaction((tx) => {
        const now = new Date();
        insertReadyAssets(tx, input.newAssets, now);
        const existing = tx
          .select({ createdAt: avatarModels.createdAt })
          .from(avatarModels)
          .where(eq(avatarModels.id, DEFAULT_MODEL_ID))
          .get();
        const row = {
          id: DEFAULT_MODEL_ID,
          builtin: true,
          name: input.name,
          version: input.version,
          author: input.author,
          license: input.license,
          modelAssetId: null,
          builtinPath: input.builtinPath,
          portraitAssetId: input.portraitAssetId,
          thumbnailAssetId: input.thumbnailAssetId,
          sourceHash: null,
          createdAt: existing && existing.createdAt.getTime() > 0 ? existing.createdAt : now,
          updatedAt: now,
        };
        tx.insert(avatarModels)
          .values(row)
          .onConflictDoUpdate({
            target: avatarModels.id,
            set: {
              name: row.name,
              version: row.version,
              author: row.author,
              license: row.license,
              builtinPath: row.builtinPath,
              portraitAssetId: row.portraitAssetId,
              thumbnailAssetId: row.thumbnailAssetId,
              createdAt: row.createdAt,
              updatedAt: row.updatedAt,
            },
          })
          .run();
      });
      return fetchModelRow(db, DEFAULT_MODEL_ID);
    },

    registerAvatarModel: (input: RegisterModelInput): StoredAvatarModel => {
      return db.transaction((tx) => {
        const now = new Date();
        if (input.newAssets?.length) {
          insertReadyAssets(tx, input.newAssets, now);
        }
        return registerModelInTx(tx, input, now);
      });
    },

    deleteAvatarModel: (id: string): string[] =>
      db.transaction((tx) => {
        const model = fetchModelRow(tx, id);
        if (id === DEFAULT_MODEL_ID || model.builtin) {
          throw new Error("默认内置模型不可删除。");
        }
        if (model.referenceCount > 0) {
          throw new Error("模型正在被角色使用，请先更换模型。");
        }
        const candidates = [
          model.modelAssetId,
          model.portraitAssetId,
          model.thumbnailAssetId,
        ];
        tx.delete(avatarModels).where(eq(avatarModels.id, id)).run();
        return deleteUnreferencedAssets(tx, candidates);
      }),

    listAvatarActions: (): AvatarAction[] => {
      const rows = db
        .select({ id: avatarActions.id })
        .from(avatarActions)
        .orderBy(asc(avatarActions.createdAt), asc(avatarActions.id))
        .all();
      return avatarActionListSchema.parse(
        rows.map((row) => {
          const { defaultRole: _d, resources: _r, ...action } = fetchActionRow(db, row.id);
          return action;
        }),
      );
    },

    fetchAvatarAction: (id: string): StoredAvatarAction => fetchActionRow(db, id),

    syncBuiltinAvatarActions: (
      actions: readonly BuiltinActionSeed[],
      sourceLabel: string,
    ): void => {
      db.transaction((tx) => {
        const now = new Date();
        const activeIds = new Set(actions.map((action) => action.id));
        const existingBuiltins = tx
          .select({ id: avatarActions.id })
          .from(avatarActions)
          .where(eq(avatarActions.builtin, true))
          .all();
        const retiredIds = existingBuiltins
          .map((row) => row.id)
          .filter((id) => !activeIds.has(id));
        if (retiredIds.length > 0) {
          tx.update(characters)
            .set({ idleBaseActionId: null })
            .where(inArray(characters.idleBaseActionId, retiredIds))
            .run();
          tx.delete(characterActions)
            .where(inArray(characterActions.actionId, retiredIds))
            .run();
          tx.delete(avatarActions)
            .where(inArray(avatarActions.id, retiredIds))
            .run();
        }
        for (const seed of actions) {
          const existing = tx
            .select({ id: avatarActions.id })
            .from(avatarActions)
            .where(eq(avatarActions.id, seed.id))
            .get();
          if (existing) {
            tx.update(avatarActions)
              .set({
                key: seed.key,
                playback: seed.playback,
                sourceLabel,
                defaultRole: seed.defaultRole,
                updatedAt: now,
              })
              .where(eq(avatarActions.id, seed.id))
              .run();
          } else {
            tx.insert(avatarActions)
              .values({
                id: seed.id,
                builtin: true,
                key: seed.key,
                name: seed.name,
                description: seed.description,
                playback: seed.playback,
                sourceLabel,
                defaultRole: seed.defaultRole,
                createdAt: now,
                updatedAt: now,
              })
              .run();
          }
        }
      });
    },

    registerAvatarAction: (input: RegisterActionInput): StoredAvatarAction =>
      db.transaction((tx) => {
        const now = new Date();
        if (input.newAssets?.length) {
          insertReadyAssets(tx, input.newAssets, now);
        }
        return registerActionInTx(tx, input, now);
      }),

    registerImportedActionPack: (input: ImportActionPackDbInput): AvatarAction[] =>
      db.transaction((tx) => {
        const now = new Date();
        if (input.newAssets.length > 0) {
          insertReadyAssets(tx, input.newAssets, now);
        }
        if (input.mountToCharacterId) {
          getCharacterStateInTx(tx, input.mountToCharacterId);
        }
        const registeredIds: string[] = [];
        for (const actionInput of input.actions) {
          const action = registerActionInTx(
            tx,
            {
              key: actionInput.key,
              name: actionInput.name,
              description: actionInput.description,
              playback: actionInput.playback,
              sourceLabel: input.sourceLabel,
              resources: actionInput.resources,
            },
            now,
          );
          registeredIds.push(action.id);
          if (input.mountToCharacterId) {
            tx.insert(characterActions)
              .values({
                characterId: input.mountToCharacterId,
                actionId: action.id,
                role: "active",
              })
              .onConflictDoNothing()
              .run();
          }
        }
        return registeredIds.map((actionId) => {
          const { defaultRole: _d, resources: _r, ...action } = fetchActionRow(tx, actionId);
          return action;
        });
      }),

    updateAvatarAction: (request: UpdateAvatarActionRequest): AvatarAction =>
      db.transaction((tx) => {
        const existing = fetchActionRow(tx, request.id);
        const nextPlayback: ActionPlayback =
          request.blendSeconds !== undefined
            ? { ...existing.playback, blendSeconds: request.blendSeconds }
            : existing.playback;
        tx.update(avatarActions)
          .set({
            ...(request.name !== undefined ? { name: request.name } : {}),
            ...(request.description !== undefined ? { description: request.description } : {}),
            playback: nextPlayback,
            updatedAt: new Date(),
          })
          .where(eq(avatarActions.id, request.id))
          .run();
        const { defaultRole: _d, resources: _r, ...updated } = fetchActionRow(tx, request.id);
        return updated;
      }),

    deleteAvatarAction: (id: string): string[] =>
      db.transaction((tx) => {
        const action = fetchActionRow(tx, id);
        if (action.builtin) {
          throw new Error("内置动作不可删除。");
        }
        if (action.referenceCount > 0) {
          throw new Error("动作正在被角色挂载，请先取消挂载。");
        }
        const candidates = action.resources.map((resource) => resource.assetId);
        tx.delete(avatarActions).where(eq(avatarActions.id, id)).run();
        return deleteUnreferencedAssets(tx, candidates);
      }),

    getCharacterAssetState: (characterId: string): CharacterAssetState =>
      getCharacterStateInTx(db, characterId),

    fetchCharacterRuntimeInput: (characterId: string): CharacterRuntimeInput => {
      const character = db
        .select()
        .from(characters)
        .where(eq(characters.id, characterId))
        .get();
      if (!character) throw new Error(`Character "${characterId}" was not found.`);
      const model = fetchModelRow(db, character.modelId);
      const idleBaseAction = character.idleBaseActionId
        ? fetchActionRow(db, character.idleBaseActionId)
        : null;
      const mountRows = db
        .select({
          actionId: characterActions.actionId,
          role: characterActions.role,
        })
        .from(characterActions)
        .where(eq(characterActions.characterId, characterId))
        .all();
      const mounts = mountRows.map((row) => ({
        action: fetchActionRow(db, row.actionId),
        role: row.role,
      }));
      return {
        characterId: character.id,
        model,
        idleBaseAction,
        mounts,
      };
    },

    setCharacterModel: (characterId: string, modelId: string): void => {
      fetchModelRow(db, modelId);
      const result = db
        .update(characters)
        .set({ modelId, updatedAt: new Date() })
        .where(eq(characters.id, characterId))
        .run();
      if (result.changes !== 1) throw new Error(`Character "${characterId}" was not found.`);
    },

    setCharacterActionMount: (
      characterId: string,
      actionId: string,
      mounted: boolean,
      role: CharacterActionRole = "active",
    ): CharacterAssetState =>
      db.transaction((tx) => {
        getCharacterStateInTx(tx, characterId);
        const action = fetchActionRow(tx, actionId);
        if (!mounted) {
          tx.delete(characterActions)
            .where(
              and(
                eq(characterActions.characterId, characterId),
                eq(characterActions.actionId, actionId),
              ),
            )
            .run();
        } else {
          if (role === "idleVariation") {
            validateIdleVariationPlayback(action.playback);
          }
          tx.insert(characterActions)
            .values({ characterId, actionId, role })
            .onConflictDoUpdate({
              target: [characterActions.characterId, characterActions.actionId],
              set: { role },
            })
            .run();
        }
        tx.update(characters)
          .set({ updatedAt: new Date() })
          .where(eq(characters.id, characterId))
          .run();
        return getCharacterStateInTx(tx, characterId);
      }),

    setCharacterIdleBase: (characterId: string, actionId: string | null): CharacterAssetState =>
      db.transaction((tx) => {
        getCharacterStateInTx(tx, characterId);
        if (actionId !== null) {
          const action = fetchActionRow(tx, actionId);
          validateIdleBasePlayback(action.playback);
        }
        tx.update(characters)
          .set({ idleBaseActionId: actionId, updatedAt: new Date() })
          .where(eq(characters.id, characterId))
          .run();
        return getCharacterStateInTx(tx, characterId);
      }),

    setCharacterCustomPortrait: (
      characterId: string,
      asset: ReadyAssetRegistration | null,
    ): string[] =>
      db.transaction((tx) => {
        const current = tx
          .select({
            id: characters.id,
            customPortraitAssetId: characters.customPortraitAssetId,
            customThumbnailAssetId: characters.customThumbnailAssetId,
          })
          .from(characters)
          .where(eq(characters.id, characterId))
          .get();
        if (!current) throw new Error(`Character "${characterId}" was not found.`);
        const now = new Date();
        if (asset) {
          insertReadyAssets(tx, [asset], now);
        }
        tx.update(characters)
          .set({
            customPortraitAssetId: asset?.id ?? null,
            updatedAt: now,
          })
          .where(eq(characters.id, characterId))
          .run();
        return deleteUnreferencedAssets(tx, [current.customPortraitAssetId]);
      }),

    setCharacterCustomThumbnail: (
      characterId: string,
      asset: ReadyAssetRegistration | null,
    ): string[] =>
      db.transaction((tx) => {
        const current = tx
          .select({
            id: characters.id,
            customThumbnailAssetId: characters.customThumbnailAssetId,
          })
          .from(characters)
          .where(eq(characters.id, characterId))
          .get();
        if (!current) throw new Error(`Character "${characterId}" was not found.`);
        const now = new Date();
        if (asset) {
          insertReadyAssets(tx, [asset], now);
        }
        tx.update(characters)
          .set({
            customThumbnailAssetId: asset?.id ?? null,
            updatedAt: now,
          })
          .where(eq(characters.id, characterId))
          .run();
        return deleteUnreferencedAssets(tx, [current.customThumbnailAssetId]);
      }),

    registerImportedCharacterPackage: (input: ImportCharacterFromPackageDbInput): string =>
      db.transaction((tx) => {
        const now = new Date();
        insertReadyAssets(tx, input.newAssets, now);
        const model = registerModelInTx(tx, input.model, now);
        const characterId = randomUUID();
        let idleBaseActionId: string | null = null;
        const mounts: { actionId: string; role: CharacterActionRole }[] = [];

        for (const actionInput of input.actions) {
          const action = registerActionInTx(
            tx,
            {
              key: actionInput.key,
              name: actionInput.name,
              description: actionInput.description,
              playback: actionInput.playback,
              sourceLabel: input.name,
              resources: actionInput.resources,
            },
            now,
          );
          if (actionInput.mountRole === "idleBase") {
            idleBaseActionId = action.id;
          } else if (actionInput.mountRole === "idleVariation" || actionInput.mountRole === "active") {
            mounts.push({ actionId: action.id, role: actionInput.mountRole });
          }
        }

        if (input.inheritDefaultIdleVariations) {
          const builtinVariations = tx
            .select({ id: avatarActions.id })
            .from(avatarActions)
            .where(
              and(
                eq(avatarActions.builtin, true),
                eq(avatarActions.defaultRole, "idleVariation"),
              ),
            )
            .all();
          for (const variation of builtinVariations) {
            if (!mounts.some((mount) => mount.actionId === variation.id)) {
              mounts.push({ actionId: variation.id, role: "idleVariation" });
            }
          }
        }

        tx.insert(characters)
          .values({
            id: characterId,
            name: input.name,
            packageId: DEFAULT_PACKAGE_ID,
            modelId: model.id,
            customPortraitAssetId: input.packagePortraitAssetId,
            customThumbnailAssetId: input.packageThumbnailAssetId,
            idleBaseActionId,
            actionsInitialized: true,
            portraitAssetId: null,
            modelConfigId: null,
            speechModelConfigId: null,
            speechVoice: null,
            useDefaultSpeechModel: true,
            useDefaultSpeechVoice: true,
            systemPrompt: input.systemPrompt,
            createdAt: now,
            updatedAt: now,
          })
          .run();

        for (const mount of mounts) {
          tx.insert(characterActions)
            .values({
              characterId,
              actionId: mount.actionId,
              role: mount.role,
            })
            .onConflictDoNothing()
            .run();
        }
        return characterId;
      }),

    listActionsMountedForCharacterIds: (actionId: string): string[] =>
      db
        .select({ id: characters.id })
        .from(characters)
        .where(
          or(
            eq(characters.idleBaseActionId, actionId),
            sql`exists (select 1 from ${characterActions} where ${characterActions.characterId} = ${characters.id} and ${characterActions.actionId} = ${actionId})`,
          ),
        )
        .all()
        .map((row) => row.id),

    backfillLegacyPackagesAndCharacters: (): void => {
      db.transaction((tx) => {
        const now = new Date();
        const packageMapping = new Map<
          string,
          {
            modelId: string;
            portraitAssetId: string | null;
            thumbnailAssetId: string | null;
            idleBaseActionId: string | null;
            actionMounts: { actionId: string; role: CharacterActionRole }[];
            inheritDefaultIdleVariations: boolean;
          }
        >();

        const legacyPackages = tx
          .select()
          .from(characterPackages)
          .where(eq(characterPackages.builtin, false))
          .all();

        for (const pack of legacyPackages) {
          if (pack.manifest?.formatVersion !== 3) continue;
          const resources = tx
            .select()
            .from(packageResources)
            .where(eq(packageResources.packageId, pack.id))
            .all();
          const resourceMap = new Map(resources.map((resource) => [resource.path, resource.assetId]));
          const modelAssetId = resourceMap.get(pack.manifest.model);
          if (!modelAssetId) continue;

          const model = registerModelInTx(
            tx,
            {
              name: pack.manifest.name,
              version: pack.manifest.version,
              author: pack.manifest.author ?? null,
              license: pack.manifest.license ?? null,
              modelAssetId,
              portraitAssetId: pack.portraitAssetId ?? null,
              thumbnailAssetId: pack.thumbnailAssetId ?? null,
              sourceHash: pack.sourceHash ?? null,
            },
            now,
          );

          const actions = tx
            .select()
            .from(packageActions)
            .where(eq(packageActions.packageId, pack.id))
            .all();
          const variationKeys = new Set(pack.manifest.idle?.variations ?? []);
          const idleBaseKey = pack.manifest.idle?.base;
          let idleBaseActionId: string | null = null;
          const actionMounts: { actionId: string; role: CharacterActionRole }[] = [];

          for (const action of actions) {
            if (!action.key || !action.playback) continue;
            const actionPaths = [
              ...packageAnimationFiles({ actions: [{ playback: action.playback }] }),
              ...packageAudioFiles({ actions: [{ playback: action.playback }] }),
              ...packageSubtitleFiles({ actions: [{ playback: action.playback }] }),
              ...packageCameraFiles({ actions: [{ playback: action.playback }] }),
            ];
            const actionResources = actionPaths
              .map((path) => {
                const assetId = resourceMap.get(path);
                return assetId ? { path, assetId } : null;
              })
              .filter((item): item is { path: string; assetId: string } => item !== null);
            const registeredAction = registerActionInTx(
              tx,
              {
                preferredId: action.id,
                key: action.key,
                name: action.name,
                description: action.description,
                playback: action.playback,
                sourceLabel: pack.manifest.name,
                resources: actionResources,
              },
              now,
            );
            if (idleBaseKey && action.key === idleBaseKey) {
              idleBaseActionId = registeredAction.id;
            } else if (variationKeys.has(action.key)) {
              actionMounts.push({ actionId: registeredAction.id, role: "idleVariation" });
            } else {
              actionMounts.push({ actionId: registeredAction.id, role: "active" });
            }
          }

          packageMapping.set(pack.id, {
            modelId: model.id,
            portraitAssetId: pack.portraitAssetId ?? null,
            thumbnailAssetId: pack.thumbnailAssetId ?? null,
            idleBaseActionId,
            actionMounts,
            inheritDefaultIdleVariations: pack.manifest.idle?.variations === undefined,
          });
        }

        const uninitializedCharacters = tx
          .select()
          .from(characters)
          .where(eq(characters.actionsInitialized, false))
          .all();

        const builtinVariations = tx
          .select({ id: avatarActions.id })
          .from(avatarActions)
          .where(
            and(
              eq(avatarActions.builtin, true),
              eq(avatarActions.defaultRole, "idleVariation"),
            ),
          )
          .all();

        for (const character of uninitializedCharacters) {
          const migrated = packageMapping.get(character.packageId);
          if (!migrated) {
            mountBuiltinDefaultsOnCharacter(tx, character.id);
            continue;
          }
          tx.update(characters)
            .set({
              modelId: migrated.modelId,
              customPortraitAssetId: character.customPortraitAssetId ?? migrated.portraitAssetId,
              customThumbnailAssetId:
                character.customThumbnailAssetId ??
                (character.customPortraitAssetId ? null : migrated.thumbnailAssetId),
              idleBaseActionId: migrated.idleBaseActionId,
              actionsInitialized: true,
            })
            .where(eq(characters.id, character.id))
            .run();
          for (const mount of migrated.actionMounts) {
            tx.insert(characterActions)
              .values({
                characterId: character.id,
                actionId: mount.actionId,
                role: mount.role,
              })
              .onConflictDoNothing()
              .run();
          }
          if (migrated.inheritDefaultIdleVariations) {
            for (const variation of builtinVariations) {
              tx.insert(characterActions)
                .values({
                  characterId: character.id,
                  actionId: variation.id,
                  role: "idleVariation",
                })
                .onConflictDoNothing()
                .run();
            }
          }
        }
      });
    },
  };
}

import { randomUUID } from "node:crypto";
import { and, asc, count, eq, inArray, notExists } from "drizzle-orm";
import {
  avatarActionSchema,
  avatarModelListSchema,
  avatarModelSchema,
  DEFAULT_MODEL_ID,
  type AvatarAction,
  type AvatarModel,
  type UpdateAvatarActionRequest,
} from "../../shared/characterAssets";
import type { ActionPlayback } from "../../shared/characterPackages";
import {
  assets,
  avatarActionResources,
  avatarActions,
  avatarModels,
  sharedActions,
  disabledBodyActions,
  disabledPackageActions,
  characterPackages,
  characters,
  messageAssets,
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
  resources: { path: string; assetId: string; sha256?: string | null }[];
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

export interface ImportActionPackDbInput {
  sourceLabel: string | null;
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
    });
  }
  return JSON.stringify({
    kind: "oneShot",
    motion: mapPath(playback.motion),
    reference: playback.reference ? mapPath(playback.reference) : null,
    layer,
    blending,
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

export function createCharacterAssetRepository(db: KataruneDatabase) {
  const countActionReferences = (tx: DbExecutor, actionId: string): number =>
    tx.select({ n: count() }).from(sharedActions)
      .where(eq(sharedActions.actionId, actionId)).get()?.n ?? 0;

  const fetchModelRow = (tx: DbExecutor, id: string): StoredAvatarModel => {
    const row = tx.select().from(avatarModels).where(eq(avatarModels.id, id)).get();
    if (!row) throw new Error("角色模型不存在。");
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
        sha256: assets.sha256,
      })
      .from(avatarActionResources)
      .innerJoin(assets, eq(avatarActionResources.assetId, assets.id))
      .where(eq(avatarActionResources.actionId, id))
      .all();
    return {
      ...avatarActionSchema.parse({
        id: row.id,
        key: row.key,
        name: row.name,
        description: row.description,
        playback: row.playback,
        sourceLabel: row.sourceLabel,
        referenceCount: countActionReferences(tx, id),
      }),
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
    input: ImportActionPackDbInput["actions"][number] & { sourceLabel: string | null },
    now: Date,
  ): StoredAvatarAction => {
    const inputMap = new Map(input.resources.map((resource) => [resource.path, resource.assetId]));
    const targetSig = playbackSignature(input.playback, inputMap);
    const candidates = tx
      .select()
      .from(avatarActions)
      .where(eq(avatarActions.key, input.key))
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
    const id = randomUUID();
    tx.insert(avatarActions)
      .values({
        id,
        key: input.key,
        name: input.name,
        description: input.description,
        playback: input.playback,
        sourceLabel: input.sourceLabel,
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

  return {
    listAvatarModels: (): AvatarModel[] => {
      const rows = db
        .select()
        .from(avatarModels)
        .orderBy(asc(avatarModels.createdAt), asc(avatarModels.id))
        .all();
      return avatarModelListSchema.parse(
        rows.map(row => {
          const { modelAssetId: _m, builtinPath: _b, sourceHash: _s, ...model } = fetchModelRow(db, row.id);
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
          createdAt: now,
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
        const candidates = [
          model.modelAssetId,
          model.portraitAssetId,
          model.thumbnailAssetId,
        ];
        tx.delete(avatarModels).where(eq(avatarModels.id, id)).run();
        return deleteUnreferencedAssets(tx, candidates);
      }),

    enabledSharedActionIds: (characterId: string): string[] =>
      db.select({ id: sharedActions.actionId }).from(sharedActions)
        .where(eq(sharedActions.characterId, characterId))
        .orderBy(asc(sharedActions.actionId)).all().map(row => row.id),

    disabledActionKeys: (characterId: string, packageId: string, bodyType?: string) => ({
      body: new Set(bodyType ? db.select({ id: disabledBodyActions.actionId }).from(disabledBodyActions)
        .where(and(eq(disabledBodyActions.characterId, characterId), eq(disabledBodyActions.bodyType, bodyType)))
        .all().map(row => row.id) : []),
      pack: new Set(db.select({ key: disabledPackageActions.actionKey }).from(disabledPackageActions)
        .where(and(eq(disabledPackageActions.characterId, characterId), eq(disabledPackageActions.packageId, packageId)))
        .all().map(row => row.key)),
    }),

    setBuiltinAction: (characterId: string, packageId: string,
      target: { bodyType: string; actionId: string } | { actionKey: string }, enabled: boolean) =>
      db.transaction(tx => {
        if (!tx.select({ id: characters.id }).from(characters).where(and(
          eq(characters.id, characterId), eq(characters.packageId, packageId),
        )).get()) throw new Error("当前形象已改变。");
        if ("bodyType" in target) {
          const t = disabledBodyActions;
          if (!enabled) tx.insert(t).values({ characterId, ...target }).onConflictDoNothing().run();
          else tx.delete(t).where(and(eq(t.characterId, characterId), eq(t.bodyType, target.bodyType),
            eq(t.actionId, target.actionId))).run();
        } else {
          const t = disabledPackageActions;
          if (!enabled) tx.insert(t).values({ characterId, packageId, ...target }).onConflictDoNothing().run();
          else tx.delete(t).where(and(eq(t.characterId, characterId), eq(t.packageId, packageId),
            eq(t.actionKey, target.actionKey))).run();
        }
      }),

    setSharedAction: (characterId: string, packageId: string, actionId: string, enabled: boolean) =>
      db.transaction(tx => {
        const current = tx.select({ id: characters.id }).from(characters).where(and(
          eq(characters.id, characterId), eq(characters.packageId, packageId),
        )).get();
        if (!current) throw new Error("人物包或动作不可用。");
        fetchActionRow(tx, actionId);
        if (enabled) tx.insert(sharedActions).values({ characterId, actionId }).onConflictDoNothing().run();
        else tx.delete(sharedActions).where(and(eq(sharedActions.characterId, characterId),
          eq(sharedActions.actionId, actionId))).run();
      }),

    listStoredAvatarActions: (ids?: string[]): StoredAvatarAction[] => {
      if (ids?.length === 0) return [];
      const rows = db.select().from(avatarActions)
        .where(ids && inArray(avatarActions.id, ids))
        .orderBy(asc(avatarActions.createdAt), asc(avatarActions.id)).all();
      const files = new Map<string, StoredAvatarAction["resources"]>();
      for (const { actionId, path, assetId, sha256 } of db.select({
        actionId: avatarActionResources.actionId, path: avatarActionResources.path,
        assetId: avatarActionResources.assetId, sha256: assets.sha256,
      }).from(avatarActionResources).innerJoin(assets, eq(avatarActionResources.assetId, assets.id))
        .where(ids && inArray(avatarActionResources.actionId, ids)).all()) {
        const resources = files.get(actionId) ?? [];
        resources.push({ path, assetId, sha256 });
        files.set(actionId, resources);
      }
      const counts = new Map(db.select({ id: sharedActions.actionId, n: count() }).from(sharedActions)
        .where(ids && inArray(sharedActions.actionId, ids)).groupBy(sharedActions.actionId).all()
        .map(({ id, n }) => [id, n]));
      return rows.map(({ createdAt: _created, updatedAt: _updated, ...row }) => ({
        ...avatarActionSchema.parse({ ...row, referenceCount: counts.get(row.id) ?? 0 }),
        resources: files.get(row.id) ?? [],
      }));
    },

    fetchAvatarAction: (id: string): StoredAvatarAction => fetchActionRow(db, id),

    registerImportedActionPack: (input: ImportActionPackDbInput): AvatarAction[] =>
      db.transaction((tx) => {
        const now = new Date();
        if (input.newAssets.length > 0) {
          insertReadyAssets(tx, input.newAssets, now);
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
        }
        return registeredIds.map((actionId) => {
          const { resources: _r, ...action } = fetchActionRow(tx, actionId);
          return action;
        });
      }),

    updateAvatarAction: (request: UpdateAvatarActionRequest): AvatarAction =>
      db.transaction((tx) => {
        tx.update(avatarActions)
          .set({
            ...(request.name !== undefined ? { name: request.name } : {}),
            ...(request.description !== undefined ? { description: request.description } : {}),
            updatedAt: new Date(),
          })
          .where(eq(avatarActions.id, request.id))
          .run();
        const { resources: _r, ...updated } = fetchActionRow(tx, request.id);
        return updated;
      }),

    deleteAvatarAction: (id: string): string[] =>
      db.transaction((tx) => {
        const action = fetchActionRow(tx, id);
        const candidates = action.resources.map((resource) => resource.assetId);
        tx.delete(avatarActions).where(eq(avatarActions.id, id)).run();
        return deleteUnreferencedAssets(tx, candidates);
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
  };
}

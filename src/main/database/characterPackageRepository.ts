import { count, eq } from "drizzle-orm";
import {
  characterPackageSchema,
  DEFAULT_PACKAGE_ID,
  primaryPlaybackFile,
  type CharacterPackage,
  type CharacterPackageManifest,
} from "../../shared/characterPackages";
import { DEFAULT_MODEL_ID } from "../../shared/characterAssets";
import { deleteUnreferencedAssets } from "./characterAssetRepository";
import {
  assets,
  avatarActions,
  avatarModels,
  characterActions,
  characters,
  characterPackages,
  packageResources,
  packageActions,
} from "./schema";
import type { KataruneDatabase, ReadyAssetRegistration } from "./types";

export interface StoredCharacterPackage extends CharacterPackage {
  sourceHash: string | null;
  resources: { path: string; assetId: string }[];
}
export interface PackageRegistration {
  id: string;
  builtin: boolean;
  sourceHash: string | null;
  manifest: CharacterPackageManifest;
  portraitAssetId: string;
  thumbnailAssetId: string | null;
  resources: { path: string; assetId: string }[];
  actions: CharacterPackage["actions"];
  newAssets: ReadyAssetRegistration[];
}
export function createCharacterPackageRepository(db: KataruneDatabase) {
  const fetchCharacterPackage = (id: string): StoredCharacterPackage => {
    const row = db
      .select()
      .from(characterPackages)
      .where(eq(characterPackages.id, id))
      .get();
    if (!row || !row.portraitAssetId)
      throw new Error("角色包不存在或尚未准备完成。");
    if (row.manifest?.formatVersion !== 3)
      throw new Error("角色包格式已更新，请按 v3 清单重新导入。");
    const actions = db
      .select()
      .from(packageActions)
      .where(eq(packageActions.packageId, id))
      .all();
    return {
      ...characterPackageSchema.parse({
        id: row.id,
        builtin: row.builtin,
        manifest: row.manifest,
        portraitAssetId: row.portraitAssetId,
        thumbnailAssetId: row.thumbnailAssetId,
        actions: actions.map(({ packageId: _p, file: _file, key, playback, ...a }) => ({ ...a, ...(key !== null ? { key } : {}), ...(playback !== null ? { playback } : {}) })),
        referenceCount:
          db
            .select({ n: count() })
            .from(characters)
            .where(eq(characters.packageId, id))
            .get()?.n ?? 0,
      }),
      sourceHash: row.sourceHash,
      resources: db
        .select({
          path: packageResources.path,
          assetId: packageResources.assetId,
        })
        .from(packageResources)
        .where(eq(packageResources.packageId, id))
        .all(),
    };
  };
  return {
    fetchCharacterPackage,
    listCharacterPackages: (): CharacterPackage[] =>
      db
        .select({ id: characterPackages.id, manifest: characterPackages.manifest })
        .from(characterPackages)
        .all()
        .filter(
          (row) => row.manifest?.formatVersion === 3 &&
            db
              .select({ portrait: characterPackages.portraitAssetId })
              .from(characterPackages)
              .where(eq(characterPackages.id, row.id))
              .get()?.portrait,
        )
        .map((row) => {
          const {
            sourceHash: _h,
            resources: _r,
            ...info
          } = fetchCharacterPackage(row.id);
          return info;
        }),
    findCharacterPackageByHash: (
      hash: string,
    ): StoredCharacterPackage | null => {
      const row = db
        .select({ id: characterPackages.id, manifest: characterPackages.manifest })
        .from(characterPackages)
        .where(eq(characterPackages.sourceHash, hash))
        .get();
      return row?.manifest?.formatVersion === 3 ? fetchCharacterPackage(row.id) : null;
    },
    registerCharacterPackage: (
      registration: PackageRegistration,
    ): StoredCharacterPackage => {
      db.transaction((tx) => {
        const now = new Date();
        for (const asset of registration.newAssets)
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
        const {
          resources,
          actions,
          newAssets: _a,
          ...row
        } = registration;
        tx.insert(characterPackages)
          .values(row)
          .onConflictDoUpdate({ target: characterPackages.id, set: row })
          .run();
        tx.delete(packageResources)
          .where(eq(packageResources.packageId, row.id))
          .run();
        tx.delete(packageActions)
          .where(eq(packageActions.packageId, row.id))
          .run();
        for (const resource of resources)
          tx.insert(packageResources)
            .values({ ...resource, packageId: row.id })
            .run();
        for (const action of actions)
          tx.insert(packageActions)
            .values({ ...action, file: primaryPlaybackFile(action.playback), packageId: row.id })
            .run();
      });
      return fetchCharacterPackage(registration.id);
    },
    bindCharacterPackage: (characterId: string, packageId: string): void => {
      const pack = fetchCharacterPackage(packageId);
      db.transaction((tx) => {
        const updatePayload: {
          packageId: string;
          updatedAt: Date;
          modelId?: string;
          customPortraitAssetId?: string | null;
          customThumbnailAssetId?: string | null;
          idleBaseActionId?: string | null;
          actionsInitialized?: boolean;
        } = { packageId, updatedAt: new Date() };
        if (packageId === DEFAULT_PACKAGE_ID) {
          const builtins = tx.select().from(avatarActions).where(eq(avatarActions.builtin, true)).all();
          if (builtins.length > 0) {
            const idleBase = builtins.find((action) => action.defaultRole === "idleBase");
            updatePayload.modelId = DEFAULT_MODEL_ID;
            updatePayload.customPortraitAssetId = null;
            updatePayload.customThumbnailAssetId = null;
            updatePayload.idleBaseActionId = idleBase?.id ?? null;
            updatePayload.actionsInitialized = true;
            tx.delete(characterActions).where(eq(characterActions.characterId, characterId)).run();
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
          }
        } else {
          const modelAssetId = pack.resources.find((resource) => resource.path === pack.manifest.model)?.assetId;
          const matchingModel = modelAssetId
            ? tx.select().from(avatarModels).where(eq(avatarModels.modelAssetId, modelAssetId)).get()
            : undefined;
          if (matchingModel) {
            updatePayload.modelId = matchingModel.id;
            updatePayload.customPortraitAssetId = matchingModel.portraitAssetId !== pack.portraitAssetId ? pack.portraitAssetId : null;
            updatePayload.customThumbnailAssetId = matchingModel.thumbnailAssetId !== pack.thumbnailAssetId ? pack.thumbnailAssetId : null;
          }
        }
        if (
          tx
            .update(characters)
            .set(updatePayload)
            .where(eq(characters.id, characterId))
            .run().changes !== 1
        ) {
          throw new Error("角色不存在。");
        }
      });
    },
    deleteCharacterPackage: (id: string): string[] =>
      db.transaction((tx) => {
        const pack = fetchCharacterPackage(id);
        if (id === DEFAULT_PACKAGE_ID || pack.builtin)
          throw new Error("默认角色包不可删除。");
        if (pack.referenceCount > 0)
          throw new Error("角色包正在被角色使用，请先更换角色包。");
        const candidates = [...new Set(pack.resources.map((r) => r.assetId))];
        tx.delete(characterPackages).where(eq(characterPackages.id, id)).run();
        return deleteUnreferencedAssets(tx, candidates);
      }),
  };
}

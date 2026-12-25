import { count, eq } from "drizzle-orm";
import {
  characterPackageSchema,
  DEFAULT_PACKAGE_ID,
  primaryPlaybackFile,
  type CharacterPackage,
  type CharacterPackageManifest,
} from "../../shared/characterPackages";
import { deleteUnreferencedAssets } from "./characterAssetRepository";
import {
  assets,
  characters,
  characterPackages,
  packageResources,
  packageActions,
  pendingAvatarChanges,
} from "./schema";
import type { KataruneDatabase, ReadyAssetRegistration } from "./types";

export interface StoredCharacterPackage extends CharacterPackage {
  sourceHash: string | null;
  resources: { path: string; assetId: string; sha256?: string | null }[];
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
    if (row.manifest?.formatVersion !== 4)
      throw new Error("角色包格式已更新，请按 v4 清单重新导入。");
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
          sha256: assets.sha256,
        })
        .from(packageResources)
        .innerJoin(assets, eq(packageResources.assetId, assets.id))
        .where(eq(packageResources.packageId, id))
        .all(),
    };
  };
  return {
    fetchCharacterPackage,
    stageAvatarChange(change: typeof pendingAvatarChanges.$inferInsert, previousId: string) {
      db.transaction(tx => {
        const owner = tx.select({ packageId: characters.packageId }).from(characters)
          .where(eq(characters.id, change.characterId)).get();
        if (owner?.packageId !== previousId) throw new Error("角色绑定已改变，请刷新后重试。");
        tx.insert(pendingAvatarChanges).values(change).run();
      });
    },
    discardAvatarChange(id: string) {
      db.delete(pendingAvatarChanges).where(eq(pendingAvatarChanges.id, id)).run();
    },
    listCharacterPackages: (): CharacterPackage[] =>
      db
        .select({ id: characterPackages.id, manifest: characterPackages.manifest })
        .from(characterPackages)
        .all()
        .filter(
          (row) => row.manifest?.formatVersion === 4 &&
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
      return row?.manifest?.formatVersion === 4 ? fetchCharacterPackage(row.id) : null;
    },
    registerCharacterPackage: (
      registration: PackageRegistration,
    ): string[] => {
      return db.transaction((tx) => {
        const previous = tx.select({ assetId: packageResources.assetId }).from(packageResources)
          .where(eq(packageResources.packageId, registration.id)).all();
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
        return deleteUnreferencedAssets(tx, previous.map(row => row.assetId));
      });
    },
    bindCharacterPackage: (characterId: string, packageId: string): void => {
      fetchCharacterPackage(packageId);
      const result = db.update(characters)
        .set({ packageId, updatedAt: new Date() })
        .where(eq(characters.id, characterId)).run();
      if (!result.changes) throw new Error("角色不存在。");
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

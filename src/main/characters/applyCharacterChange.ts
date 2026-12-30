import { diagnostic } from "../diagnostics/logger";
import { randomUUID } from "node:crypto";
import type { RuntimeCharacterPackage } from "../../shared/characterPackages";
import type { AvatarService } from "../avatar/avatarService";
import type { DatabaseRuntime } from "../database/database";

type Player = Pick<AvatarService, "status" | "beginPackageChange" | "updateAction" | "updateOptions" | "switchPackage" | "failDesktop">;

// No SQLite transaction spans a Player round trip. Until persist succeeds,
// the committed database rows remain the only recovery point.
export async function applyCharacterChange<T>(
  db: DatabaseRuntime,
  avatar: Player,
  characterId: string,
  previous: RuntimeCharacterPackage,
  candidate: RuntimeCharacterPackage,
  persist: () => T,
  change?: string | { options: true },
  signal?: AbortSignal,
): Promise<T> {
  let staged: string | undefined;
  const actionId = typeof change === "string" ? change : undefined;
  const beforeCommit = (id: string) => {
    if (staged) return; // Restoring the persisted version after a failed save.
    signal?.throwIfAborted();
    db.stageAvatarChange({ id, characterId, packageId: candidate.id, version: candidate.version, actionId: actionId ?? null }, previous.id);
    staged = id;
  };
  const unlock = avatar.beginPackageChange(characterId, previous, candidate, beforeCommit);
  const apply = (from: RuntimeCharacterPackage, to: RuntimeCharacterPackage) => {
    if (actionId) return avatar.updateAction(characterId, from, to, actionId);
    if (change) return avatar.updateOptions(characterId, from, to);
    return avatar.switchPackage(characterId, to);
  };
  try {
    await apply(previous, candidate);
    try {
      // If no Player is displaying the character, nothing was sent to Unity.
      if (!staged) beforeCommit(randomUUID());
      signal?.throwIfAborted();
      return persist();
    } catch (error) {
      if (avatar.status.binding?.characterId === characterId) {
        try { await apply(candidate, previous); }
        catch { avatar.failDesktop("保存失败且无法恢复原角色，请手动重试。"); }
      }
      throw error;
    }
  } finally {
    try {
      // This marker has no authority. Startup also discards orphaned markers.
      if (staged) db.discardAvatarChange(staged);
    } catch (error) {
      diagnostic("error", "avatar.change-marker-cleanup", {}, error);
    } finally { unlock(); }
  }
}

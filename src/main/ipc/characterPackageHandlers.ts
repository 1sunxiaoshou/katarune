import { OperationRejected, parseRequest } from "../diagnostics/operationRejected";
import { diagnosticIpcMain } from "../diagnostics/ipc";
import { BrowserWindow, dialog } from "electron";
import {
  PACKAGE_CHANNELS,
  packageIdRequestSchema,
  packageImportRequestSchema,
  packageBindSchema,
  type RuntimeCharacterPackage,
} from "../../shared/characterPackages";
import type { CharacterPackageService } from "../characters/characterPackageService";
import type { DatabaseRuntime } from "../database/database";
import type { AvatarService } from "../avatar/avatarService";
import { CHARACTER_ASSET_CHANNELS, actionScopeSchema, toggleActionSchema, avatarActionSchema } from "../../shared/characterAssets";

export function registerCharacterPackageHandlers(
  service: CharacterPackageService,
  db: DatabaseRuntime,
  avatar: AvatarService,
): void {
  const owners = new Map<string, { senderId: number; canceled: boolean }>();
  const binding = new Set<string>();
  async function applySelection(
    characterId: string, previous: RuntimeCharacterPackage, candidate: RuntimeCharacterPackage,
    commit: () => void, sharedActionId?: string,
  ) {
    const apply = (from: RuntimeCharacterPackage, to: RuntimeCharacterPackage) => sharedActionId
      ? avatar.updateSharedAction(characterId, from, to, sharedActionId)
      : avatar.switchPackage(characterId, to);
    await apply(previous, candidate);
    try {
      commit();
    } catch (error) {
      try {
        await apply(candidate, previous);
      } catch {
        // Never leave unsaved grants active if the previous assets also failed to load.
        if (avatar.status.binding?.characterId === characterId) avatar.stop();
      }
      throw error;
    }
  }
  diagnosticIpcMain.handle(CHARACTER_ASSET_CHANNELS.listActions, (_event, value: unknown) => {
    const { characterId, packageId } = parseRequest(actionScopeSchema, value);
    return service.actionLibrary(characterId, packageId);
  });
  diagnosticIpcMain.handle(CHARACTER_ASSET_CHANNELS.deleteAction, (_event, value: unknown) => {
    service.deleteSharedAction(parseRequest(avatarActionSchema.shape.id, value));
    return { success: true };
  });
  diagnosticIpcMain.handle(CHARACTER_ASSET_CHANNELS.toggleAction, async (_event, value: unknown) => {
    const change = parseRequest(toggleActionSchema, value);
    const { characterId, packageId, actionId, enabled } = change;
    if (binding.has(characterId)) throw new OperationRejected("operation-in-progress");
    service.checkSelection(characterId, packageId);
    const release = service.retain(packageId);
    binding.add(characterId);
    try {
      const previous = service.runtimeForCharacter(characterId);
      const candidate = service.runtime(packageId, characterId, change);
      await applySelection(characterId, previous, candidate,
        () => db.setSharedAction(characterId, packageId, actionId, enabled), actionId);
      return { success: true };
    } finally {
      binding.delete(characterId);
      release();
    }
  });
  diagnosticIpcMain.handle(PACKAGE_CHANNELS.list, () => service.list());
  diagnosticIpcMain.handle(PACKAGE_CHANNELS.detail, (_event, value: unknown) =>
    service.detail(parseRequest(packageIdRequestSchema, value).id),
  );
  diagnosticIpcMain.handle(PACKAGE_CHANNELS.remove, (_event, value: unknown) => {
    service.remove(parseRequest(packageIdRequestSchema, value).id);
    return { success: true };
  });
  diagnosticIpcMain.handle(PACKAGE_CHANNELS.cancel, (event, value: unknown) => {
    const { requestId } = parseRequest(packageImportRequestSchema, value);
    const job = owners.get(requestId);
    if (job && job.senderId !== event.sender.id) throw new OperationRejected("ownership-mismatch");
    if (job?.senderId === event.sender.id) {
      job.canceled = true;
      service.cancel(requestId);
    }
    return { success: true };
  });
  diagnosticIpcMain.handle(PACKAGE_CHANNELS.import, async (event, value: unknown) => {
    const { requestId } = parseRequest(packageImportRequestSchema, value);
    if (owners.has(requestId)) throw new OperationRejected("operation-in-progress");
    const job = { senderId: event.sender.id, canceled: false };
    owners.set(requestId, job);
    const cancel = () => {
      job.canceled = true;
      service.cancel(requestId);
    };
    event.sender.once("destroyed", cancel);
    try {
      const owner = BrowserWindow.fromWebContents(event.sender);
      const options = {
        properties: ["openFile" as const],
        filters: [
          { name: "角色包", extensions: ["katarune-character", "zip"] },
        ],
      };
      const selection = owner
        ? await dialog.showOpenDialog(owner, options)
        : await dialog.showOpenDialog(options);
      if (job.canceled || selection.canceled || !selection.filePaths[0])
        return { canceled: true, package: null };
      event.sender.send(PACKAGE_CHANNELS.progress, { requestId, phase: "reading", files: 0 });
      const pack = await service.import(
        selection.filePaths[0],
        requestId,
        (value) => {
          if (!event.sender.isDestroyed())
            event.sender.send(PACKAGE_CHANNELS.progress, value);
        },
      );
      return { canceled: false, package: pack };
    } catch (error) {
      if (error instanceof Error && error.name === "AbortError") return { canceled: true, package: null };
      throw error;
    } finally {
      owners.delete(requestId);
      event.sender.removeListener("destroyed", cancel);
    }
  });
  diagnosticIpcMain.handle(PACKAGE_CHANNELS.bind, async (_event, value: unknown) => {
    const { characterId, packageId } = parseRequest(packageBindSchema, value);
    if (binding.has(characterId)) throw new OperationRejected("operation-in-progress");
    binding.add(characterId);
    const releases: (() => void)[] = [];
    try {
      const current = db.fetchCharacter(characterId);
      const target = packageId ?? current.previousPackageId;
      if (!target || !current.packageId) throw new OperationRejected("configuration-required", "没有可恢复的原有组合。");
      if (current.usesPackage !== false) releases.push(service.retain(current.packageId));
      if (packageId !== null) releases.push(service.retain(target));
      const previousRuntime = service.runtimeForCharacter(characterId);
      const candidate = packageId === null ? service.legacyRuntime(characterId) : service.runtime(target, characterId);
      await applySelection(characterId, previousRuntime, candidate,
        () => db.bindCharacterPackage(characterId, packageId));
      return db.fetchCharacter(characterId);
    } finally {
      releases.forEach((release) => release());
      binding.delete(characterId);
    }
  });
}

import { applyCharacterChange } from "../characters/applyCharacterChange";
import { OperationRejected, parseRequest } from "../diagnostics/operationRejected";
import { diagnosticIpcMain } from "../diagnostics/ipc";
import { openFiles } from "../fileDialogs";
import {
  PACKAGE_CHANNELS,
  packageIdRequestSchema,
  packageImportRequestSchema,
  packageBindSchema,
  setPackageOptionSchema,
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
    commit: () => void, changedActionId?: string,
  ) {
    return applyCharacterChange(db, avatar, characterId, previous, candidate, commit, changedActionId);
  }
  diagnosticIpcMain.handle(CHARACTER_ASSET_CHANNELS.listActions, (_event, value: unknown) => {
    const { characterId, packageId } = parseRequest(actionScopeSchema, value);
    return service.actionLibrary(characterId, packageId);
  });
  // Serialize writes against the runtime snapshot. A delete can affect a different
  // character from the one open in the editor.
  let writes = Promise.resolve();
  function enqueue(change: () => Promise<void>) {
    const operation = writes.then(change);
    writes = operation.catch(() => {});
    return operation.then(() => ({ success: true as const }));
  }
  diagnosticIpcMain.handle(CHARACTER_ASSET_CHANNELS.deleteAction, (_event, value: unknown) => {
    const id = parseRequest(avatarActionSchema.shape.id, value);
    return enqueue(async () => {
      const remove = () => service.deleteSharedAction(id, cleanup => avatar.afterActionRelease(id, cleanup));
      const current = avatar.status.binding?.characterId;
      if (!current || !db.enabledSharedActionIds(current).includes(id)) return remove();
      if (binding.has(current)) throw new OperationRejected("operation-in-progress");
      binding.add(current);
      try {
        const previous = avatar.activeActionsFor(current) ?? service.runtimeForCharacter(current);
        const candidate = service.changeAction(previous, { actionId: id, enabled: false });
        await applySelection(current, previous, candidate, remove, id);
      } finally { binding.delete(current); }
    });
  });
  diagnosticIpcMain.handle(CHARACTER_ASSET_CHANNELS.toggleAction, (_event, value: unknown) => {
    const change = parseRequest(toggleActionSchema, value);
    return enqueue(async () => {
      const { characterId, packageId, actionId, enabled } = change;
      if (binding.has(characterId)) throw new OperationRejected("operation-in-progress");
      service.checkSelection(characterId, packageId);
      const release = service.retain(packageId);
      binding.add(characterId);
      try {
        const previous = avatar.activeActionsFor(characterId) ?? service.runtimeForCharacter(characterId);
        if (previous.id !== packageId) throw new OperationRejected("ownership-mismatch");
        const target = service.builtinTarget(previous, actionId);
        const candidate = service.changeAction(previous, change);
        await applySelection(characterId, previous, candidate, () => {
          if (target) db.setBuiltinAction(characterId, packageId, target, enabled);
          else db.setSharedAction(characterId, packageId, actionId, enabled);
        }, actionId);
      } finally {
        binding.delete(characterId);
        release();
      }
    });
  });
  diagnosticIpcMain.handle(PACKAGE_CHANNELS.list, () => service.list());
  diagnosticIpcMain.handle(PACKAGE_CHANNELS.options, (_event, value: unknown) => {
    const { characterId, packageId } = parseRequest(packageBindSchema, value);
    return service.packageOptions(characterId, packageId);
  });
  diagnosticIpcMain.handle(PACKAGE_CHANNELS.setOption, (_event, value: unknown) => {
    const change = parseRequest(setPackageOptionSchema, value);
    return enqueue(async () => {
      const { characterId, packageId } = change;
      if (binding.has(characterId)) throw new OperationRejected("operation-in-progress");
      const release = service.retain(packageId);
      binding.add(characterId);
      try {
        const previous = avatar.activeActionsFor(characterId) ?? service.runtimeForCharacter(characterId);
        const candidate = service.changeOption(previous, change);
        await applyCharacterChange(db, avatar, characterId, previous, candidate,
          () => db.setPackageOption(change), { options: true });
      } finally {
        binding.delete(characterId);
        release();
      }
    });
  });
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
      const options = {
        properties: ["openFile" as const],
        filters: [
          { name: "角色包", extensions: ["katarune-character", "zip"] },
        ],
      };
      const selection = await openFiles("characterPackages", event.sender, options);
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
      releases.push(service.retain(current.packageId));
      releases.push(service.retain(packageId));
      const previousRuntime = service.runtimeForCharacter(characterId);
      const candidate = service.runtime(packageId, characterId);
      await applySelection(characterId, previousRuntime, candidate,
        () => db.bindCharacterPackage(characterId, packageId));
      return db.fetchCharacter(characterId);
    } finally {
      releases.forEach((release) => release());
      binding.delete(characterId);
    }
  });
}

import { OperationRejected, parseRequest } from "../diagnostics/operationRejected";
import { diagnosticIpcMain } from "../diagnostics/ipc";
import { BrowserWindow, dialog } from "electron";
import {
  PACKAGE_CHANNELS,
  packageIdRequestSchema,
  packageImportRequestSchema,
  packageBindSchema,
} from "../../shared/characterPackages";
import type { CharacterPackageService } from "../characters/characterPackageService";
import type { DatabaseRuntime } from "../database/database";
import type { AvatarService } from "../avatar/avatarService";

export function registerCharacterPackageHandlers(
  service: CharacterPackageService,
  db: DatabaseRuntime,
  avatar: AvatarService,
): void {
  const owners = new Map<string, { senderId: number; canceled: boolean }>();
  const binding = new Set<string>();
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
      const candidate = packageId === null ? service.legacyRuntime(characterId) : service.runtime(target);
      await avatar.switchPackage(characterId, candidate);
      try {
        db.bindCharacterPackage(characterId, packageId);
      } catch (error) {
        await avatar.switchPackage(characterId, previousRuntime);
        throw error;
      }
      return db.fetchCharacter(characterId);
    } finally {
      releases.forEach((release) => release());
      binding.delete(characterId);
    }
  });
}

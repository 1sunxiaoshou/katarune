import { BrowserWindow, dialog } from "electron";
import {
  CHARACTER_ASSET_CHANNELS,
  characterAssetCharacterRequestSchema,
  characterExportRequestSchema,
  characterImportRequestSchema,
} from "../../shared/characterAssets";
import type { CharacterPackageService } from "../characters/characterPackageService";
import type { DatabaseRuntime } from "../database/database";
import { diagnosticIpcMain } from "../diagnostics/ipc";
import { OperationRejected, parseRequest } from "../diagnostics/operationRejected";
import { registerActionLibraryHandlers } from "./actionLibraryHandlers";

export function registerCharacterAssetHandlers(
  service: CharacterPackageService,
  db: DatabaseRuntime,
): void {
  const owners = new Map<string, { senderId: number; canceled: boolean }>();

  const handleImagePick = async (
    event: Electron.IpcMainInvokeEvent,
    value: unknown,
    slot: "portrait" | "thumbnail",
  ) => {
    const { characterId } = parseRequest(
      characterAssetCharacterRequestSchema,
      value,
    );
    const owner = BrowserWindow.fromWebContents(event.sender);
    const options = {
      properties: ["openFile" as const],
      filters: [{ name: "图片", extensions: ["png", "jpg", "jpeg", "webp"] }],
    };
    const selection = owner
      ? await dialog.showOpenDialog(owner, options)
      : await dialog.showOpenDialog(options);
    if (selection.canceled || !selection.filePaths[0]) {
      return { canceled: true, character: null };
    }
    const character =
      slot === "portrait"
        ? await service.replaceCharacterPortrait(
            characterId,
            selection.filePaths[0],
          )
        : await service.replaceCharacterThumbnail(
            characterId,
            selection.filePaths[0],
          );
    return { canceled: false, character };
  };

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.replacePortrait,
    (event, value: unknown) => handleImagePick(event, value, "portrait"),
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.clearPortrait,
    (_event, value: unknown) =>
      service.clearCharacterPortrait(
        parseRequest(characterAssetCharacterRequestSchema, value).characterId,
      ),
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.replaceThumbnail,
    (event, value: unknown) => handleImagePick(event, value, "thumbnail"),
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.clearThumbnail,
    (_event, value: unknown) =>
      service.clearCharacterThumbnail(
        parseRequest(characterAssetCharacterRequestSchema, value).characterId,
      ),
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.cancelImport,
    (event, value: unknown) => {
      const { requestId } = parseRequest(characterImportRequestSchema, value);
      const job = owners.get(requestId);
      if (job && job.senderId !== event.sender.id) {
        throw new OperationRejected("ownership-mismatch");
      }
      if (job?.senderId === event.sender.id) {
        job.canceled = true;
        service.cancel(requestId);
      }
      return { success: true };
    },
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.importCharacter,
    async (event, value: unknown) => {
      const { requestId } = parseRequest(characterImportRequestSchema, value);
      if (owners.has(requestId)) {
        throw new OperationRejected("operation-in-progress");
      }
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
          title: "导入角色包",
          properties: ["openFile" as const],
          filters: [
            { name: "角色包", extensions: ["katarune-character", "zip"] },
          ],
        };
        const selection = owner
          ? await dialog.showOpenDialog(owner, options)
          : await dialog.showOpenDialog(options);
        if (job.canceled || selection.canceled || !selection.filePaths[0]) {
          return { canceled: true, character: null };
        }
        if (!event.sender.isDestroyed()) {
          event.sender.send(CHARACTER_ASSET_CHANNELS.progress, {
            requestId,
            phase: "reading",
            files: 0,
          });
        }
        const character = await service.importCharacterFromPackage(
          selection.filePaths[0],
          requestId,
          (progressValue) => {
            if (!event.sender.isDestroyed()) {
              event.sender.send(CHARACTER_ASSET_CHANNELS.progress, progressValue);
            }
          },
        );
        return { canceled: false, character };
      } catch (error) {
        if (error instanceof Error && error.name === "AbortError") return { canceled: true, character: null };
        throw error;
      } finally {
        owners.delete(requestId);
        event.sender.removeListener("destroyed", cancel);
      }
    },
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.exportCharacter,
    async (event, value: unknown) => {
      const { characterId } = parseRequest(characterExportRequestSchema, value);
      const character = db.fetchCharacter(characterId);
      const safeName =
        character.name.replace(/[\\/:*?"<>|\u0000-\u001f]/g, "_").trim() ||
        "character";
      const owner = BrowserWindow.fromWebContents(event.sender);
      const options: Electron.SaveDialogOptions = {
        title: "导出角色包",
        defaultPath: `${safeName}.zip`,
        properties: ["showOverwriteConfirmation"],
        filters: [{ name: "角色包", extensions: ["zip", "katarune-character"] }],
      };
      const selection = owner
        ? await dialog.showSaveDialog(owner, options)
        : await dialog.showSaveDialog(options);
      if (selection.canceled || !selection.filePath) {
        return { canceled: true };
      }
      await service.exportCharacterToPackage(characterId, selection.filePath);
      return { canceled: false };
    },
  );
  registerActionLibraryHandlers(service, owners);
}

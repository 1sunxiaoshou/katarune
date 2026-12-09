import { randomUUID } from "node:crypto";
import { basename } from "node:path";
import { BrowserWindow, dialog } from "electron";
import {
  avatarActionIdRequestSchema,
  avatarModelIdRequestSchema,
  CHARACTER_ASSET_CHANNELS,
  characterAssetCharacterRequestSchema,
  characterExportRequestSchema,
  characterImportRequestSchema,
  importActionPackRequestSchema,
  importModelRequestSchema,
  importSingleActionRequestSchema,
  pickActionImportFileRequestSchema,
  setCharacterActionMountRequestSchema,
  setCharacterIdleBaseRequestSchema,
  setCharacterModelRequestSchema,
  updateAvatarActionRequestSchema,
  type ActionImportFileKind,
} from "../../shared/characterAssets";
import type { AvatarService } from "../avatar/avatarService";
import type { CharacterPackageService } from "../characters/characterPackageService";
import type { DatabaseRuntime } from "../database/database";
import { diagnosticIpcMain } from "../diagnostics/ipc";
import { OperationRejected, parseRequest } from "../diagnostics/operationRejected";

export function registerCharacterAssetHandlers(
  service: CharacterPackageService,
  db: DatabaseRuntime,
  avatar: AvatarService,
): void {
  const owners = new Map<string, { senderId: number; canceled: boolean }>();
  const mutatingCharacters = new Set<string>();
  const pickedFiles = new Map<
    string,
    { path: string; kind: ActionImportFileKind; senderId: number; expiresAt: number }
  >();
  const cleanupSenders = new Set<number>();

  const prunePickedFiles = (): void => {
    const now = Date.now();
    for (const [token, entry] of pickedFiles) {
      if (entry.expiresAt <= now) pickedFiles.delete(token);
    }
  };

  const trackSenderForTokens = (sender: Electron.WebContents): void => {
    if (cleanupSenders.has(sender.id)) return;
    cleanupSenders.add(sender.id);
    sender.once("destroyed", () => {
      cleanupSenders.delete(sender.id);
      for (const [token, entry] of pickedFiles) {
        if (entry.senderId === sender.id) pickedFiles.delete(token);
      }
    });
  };

  const resolvePickedToken = (
    token: string,
    senderId: number,
    expectedKind: ActionImportFileKind,
  ): string => {
    prunePickedFiles();
    const entry = pickedFiles.get(token);
    if (!entry) {
      throw new OperationRejected("resource-unavailable", "所选文件已过期，请重新选择文件。");
    }
    if (entry.senderId !== senderId) {
      throw new OperationRejected("ownership-mismatch");
    }
    if (entry.kind !== expectedKind) {
      throw new OperationRejected("unsupported-media", "所选文件类型与当前槽位不匹配。");
    }
    return entry.path;
  };

  const applyCharacterModelSwitch = (characterId: string, modelId: string) =>
    withCharacterMutation(characterId, async () => {
      const previousModelId = service.getCharacterState(characterId).modelId;
      const releases = [
        service.retainModel(previousModelId),
        service.retainModel(modelId),
      ];
      try {
        const updated = service.setCharacterModel(characterId, modelId);
        try {
          await avatar.switchPackage(
            characterId,
            service.runtimeForCharacter(characterId),
          );
        } catch (error) {
          service.setCharacterModel(characterId, previousModelId);
          throw error;
        }
        return updated;
      } finally {
        releases.forEach((release) => release());
      }
    });

  const withCharacterMutation = async <T>(
    characterId: string,
    fn: () => Promise<T>,
  ): Promise<T> => {
    if (mutatingCharacters.has(characterId)) {
      throw new OperationRejected("operation-in-progress");
    }
    mutatingCharacters.add(characterId);
    try {
      return await fn();
    } finally {
      mutatingCharacters.delete(characterId);
    }
  };

  diagnosticIpcMain.handle(CHARACTER_ASSET_CHANNELS.listModels, () =>
    service.listModels(),
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.deleteModel,
    (_event, value: unknown) => {
      service.deleteModel(parseRequest(avatarModelIdRequestSchema, value).id);
      return { success: true };
    },
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.setCharacterModel,
    (_event, value: unknown) => {
      const { characterId, modelId } = parseRequest(
        setCharacterModelRequestSchema,
        value,
      );
      return applyCharacterModelSwitch(characterId, modelId);
    },
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.importModel,
    async (event, value: unknown) => {
      const { requestId, characterId } = parseRequest(importModelRequestSchema, value);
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
          title: "导入 VRM 模型",
          properties: ["openFile" as const],
          filters: [{ name: "VRM 模型", extensions: ["vrm"] }],
        };
        const selection = owner
          ? await dialog.showOpenDialog(owner, options)
          : await dialog.showOpenDialog(options);
        if (job.canceled || selection.canceled || !selection.filePaths[0]) {
          return { canceled: true, model: null };
        }
        if (!event.sender.isDestroyed()) {
          event.sender.send(CHARACTER_ASSET_CHANNELS.progress, {
            requestId,
            phase: "reading",
            files: 1,
          });
        }
        const importedModel = await service.importModelFromVrm(
          selection.filePaths[0],
          requestId,
          (progressValue) => {
            if (!event.sender.isDestroyed()) {
              event.sender.send(CHARACTER_ASSET_CHANNELS.progress, progressValue);
            }
          },
        );
        if (!event.sender.isDestroyed()) {
          event.sender.send(CHARACTER_ASSET_CHANNELS.progress, { requestId, phase: "activating", files: 1 });
        }
        try {
          await applyCharacterModelSwitch(characterId, importedModel.id);
        } catch (error) {
          if (importedModel.referenceCount === 0) {
            try {
              service.deleteModel(importedModel.id);
            } catch {
              // Best-effort cleanup of a newly imported model that failed live load.
            }
          }
          throw error;
        }
        const refreshed =
          service.listModels().find((item) => item.id === importedModel.id) ??
          importedModel;
        return { canceled: false, model: refreshed };
      } catch (error) {
        if (error instanceof Error && error.name === "AbortError") return { canceled: true, model: null };
        throw error;
      } finally {
        owners.delete(requestId);
        event.sender.removeListener("destroyed", cancel);
      }
    },
  );

  diagnosticIpcMain.handle(CHARACTER_ASSET_CHANNELS.listActions, () =>
    service.listActions(),
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.updateAction,
    async (_event, value: unknown) => {
      const request = parseRequest(updateAvatarActionRequestSchema, value);
      const updated = service.updateAction(request);
      const boundCharacterId = avatar.status.binding?.characterId;
      if (
        boundCharacterId &&
        !avatar.liveActive &&
        db.listActionsMountedForCharacterIds(request.id).includes(boundCharacterId)
      ) {
        await avatar
          .switchPackage(
            boundCharacterId,
            service.runtimeForCharacter(boundCharacterId),
          )
          .catch(() => {});
      }
      return updated;
    },
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.deleteAction,
    (_event, value: unknown) => {
      service.deleteAction(parseRequest(avatarActionIdRequestSchema, value).id);
      return { success: true };
    },
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.getCharacterState,
    (_event, value: unknown) =>
      service.getCharacterState(
        parseRequest(characterAssetCharacterRequestSchema, value).characterId,
      ),
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.setCharacterActionMount,
    (_event, value: unknown) => {
      const { characterId, actionId, mounted, role } = parseRequest(
        setCharacterActionMountRequestSchema,
        value,
      );
      return withCharacterMutation(characterId, async () => {
        const previousMount = service
          .getCharacterState(characterId)
          .mounts.find((mount) => mount.actionId === actionId);
        const state = service.setCharacterActionMount(
          characterId,
          actionId,
          mounted,
          role,
        );
        try {
          await avatar.switchPackage(
            characterId,
            service.runtimeForCharacter(characterId),
          );
        } catch (error) {
          if (previousMount) {
            service.setCharacterActionMount(
              characterId,
              actionId,
              true,
              previousMount.role,
            );
          } else {
            service.setCharacterActionMount(characterId, actionId, false);
          }
          throw error;
        }
        return state;
      });
    },
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.setCharacterIdleBase,
    (_event, value: unknown) => {
      const { characterId, actionId } = parseRequest(
        setCharacterIdleBaseRequestSchema,
        value,
      );
      return withCharacterMutation(characterId, async () => {
        const previousIdleBase =
          service.getCharacterState(characterId).idleBaseActionId;
        const state = service.setCharacterIdleBase(characterId, actionId);
        try {
          await avatar.switchPackage(
            characterId,
            service.runtimeForCharacter(characterId),
          );
        } catch (error) {
          service.setCharacterIdleBase(characterId, previousIdleBase);
          throw error;
        }
        return state;
      });
    },
  );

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
    CHARACTER_ASSET_CHANNELS.pickActionFile,
    async (event, value: unknown) => {
      const { kind } = parseRequest(pickActionImportFileRequestSchema, value);
      trackSenderForTokens(event.sender);
      prunePickedFiles();
      const filterMap: Record<ActionImportFileKind, { title: string; filters: Electron.FileFilter[] }> = {
        motion: {
          title: "选择动作文件",
          filters: [{ name: "动作文件", extensions: ["vrma", "bundle"] }],
        },
        audio: {
          title: "选择配乐文件",
          filters: [
            { name: "音频文件", extensions: ["mp3", "wav", "ogg", "flac", "m4a", "aac", "aif", "aiff"] },
          ],
        },
        subtitles: {
          title: "选择歌词 / 字幕文件",
          filters: [{ name: "SRT 字幕", extensions: ["srt"] }],
        },
        camera: {
          title: "选择镜头文件",
          filters: [{ name: "glTF 2.0 镜头", extensions: ["glb"] }],
        },
      };
      const config = filterMap[kind];
      const owner = BrowserWindow.fromWebContents(event.sender);
      const options: Electron.OpenDialogOptions = {
        title: config.title,
        properties: ["openFile"],
        filters: config.filters,
      };
      const selection = owner
        ? await dialog.showOpenDialog(owner, options)
        : await dialog.showOpenDialog(options);
      if (selection.canceled || !selection.filePaths[0]) {
        return { canceled: true, token: null, fileName: null };
      }
      const token = randomUUID();
      pickedFiles.set(token, {
        path: selection.filePaths[0],
        kind,
        senderId: event.sender.id,
        expiresAt: Date.now() + 30 * 60 * 1000,
      });
      return {
        canceled: false,
        token,
        fileName: basename(selection.filePaths[0]),
      };
    },
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.importSingleAction,
    async (event, value: unknown) => {
      const request = parseRequest(importSingleActionRequestSchema, value);
      if (owners.has(request.requestId)) {
        throw new OperationRejected("operation-in-progress");
      }
      const job = { senderId: event.sender.id, canceled: false };
      owners.set(request.requestId, job);
      const cancel = () => {
        job.canceled = true;
        service.cancel(request.requestId);
      };
      event.sender.once("destroyed", cancel);
      const consumedTokens: string[] = [request.motionToken];
      try {
        const motionPath = resolvePickedToken(request.motionToken, event.sender.id, "motion");
        const enterPath = request.enterToken
          ? (consumedTokens.push(request.enterToken),
            resolvePickedToken(request.enterToken, event.sender.id, "motion"))
          : undefined;
        const exitPath = request.exitToken
          ? (consumedTokens.push(request.exitToken),
            resolvePickedToken(request.exitToken, event.sender.id, "motion"))
          : undefined;
        const audioPath = request.audioToken
          ? (consumedTokens.push(request.audioToken),
            resolvePickedToken(request.audioToken, event.sender.id, "audio"))
          : undefined;
        const subtitlesPath = request.subtitlesToken
          ? (consumedTokens.push(request.subtitlesToken),
            resolvePickedToken(request.subtitlesToken, event.sender.id, "subtitles"))
          : undefined;
        const cameraPath = request.cameraToken
          ? (consumedTokens.push(request.cameraToken),
            resolvePickedToken(request.cameraToken, event.sender.id, "camera"))
          : undefined;

        const action = await service.importSingleAction(
          {
            requestId: request.requestId,
            characterId: request.characterId,
            mountToCharacter: request.mountToCharacter,
            name: request.name,
            description: request.description,
            kind: request.kind,
            ...(request.layer !== undefined ? { layer: request.layer } : {}),
            ...(request.blendSeconds !== undefined ? { blendSeconds: request.blendSeconds } : {}),
            motionPath,
            ...(enterPath ? { enterPath } : {}),
            ...(exitPath ? { exitPath } : {}),
            ...(audioPath ? { audioPath } : {}),
            ...(subtitlesPath ? { subtitlesPath } : {}),
            ...(cameraPath ? { cameraPath } : {}),
          },
          (progressValue) => {
            if (!event.sender.isDestroyed()) {
              event.sender.send(CHARACTER_ASSET_CHANNELS.progress, progressValue);
            }
          },
        );
        for (const token of consumedTokens) pickedFiles.delete(token);
        if (request.mountToCharacter) {
          await withCharacterMutation(request.characterId, () =>
            avatar.switchPackage(
              request.characterId,
              service.runtimeForCharacter(request.characterId),
            ),
          );
        }
        const refreshed =
          service.listActions().find((item) => item.id === action.id) ?? action;
        return { action: refreshed };
      } finally {
        owners.delete(request.requestId);
        event.sender.removeListener("destroyed", cancel);
      }
    },
  );

  diagnosticIpcMain.handle(
    CHARACTER_ASSET_CHANNELS.importActionPack,
    async (event, value: unknown) => {
      const { requestId, characterId } = parseRequest(importActionPackRequestSchema, value);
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
          title: "导入动作扩展包",
          properties: ["openFile" as const],
          filters: [{ name: "动作扩展包", extensions: ["zip"] }],
        };
        const selection = owner
          ? await dialog.showOpenDialog(owner, options)
          : await dialog.showOpenDialog(options);
        if (job.canceled || selection.canceled || !selection.filePaths[0]) {
          return { canceled: true, actions: [] };
        }
        if (!event.sender.isDestroyed()) {
          event.sender.send(CHARACTER_ASSET_CHANNELS.progress, {
            requestId,
            phase: "reading",
            files: 0,
          });
        }
        const actions = await service.importActionPack(
          selection.filePaths[0],
          requestId,
          characterId,
          (progressValue) => {
            if (!event.sender.isDestroyed()) {
              event.sender.send(CHARACTER_ASSET_CHANNELS.progress, progressValue);
            }
          },
        );
        if (!event.sender.isDestroyed()) {
          event.sender.send(CHARACTER_ASSET_CHANNELS.progress, { requestId, phase: "activating", files: actions.length });
        }
        await withCharacterMutation(characterId, () =>
          avatar.switchPackage(
            characterId,
            service.runtimeForCharacter(characterId),
          ),
        );
        return { canceled: false, actions };
      } catch (error) {
        if (error instanceof Error && error.name === "AbortError") return { canceled: true, actions: [] };
        throw error;
      } finally {
        owners.delete(requestId);
        event.sender.removeListener("destroyed", cancel);
      }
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
}

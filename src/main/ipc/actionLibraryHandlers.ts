import { randomUUID } from "node:crypto";
import { basename, extname } from "node:path";
import { BrowserWindow, dialog, type WebContents } from "electron";
import {
  CHARACTER_ASSET_CHANNELS as channels,
  actionImportFileKindSchema,
  importActionPackRequestSchema,
  importSingleActionRequestSchema,
  type ActionImportFileKind,
} from "../../shared/characterAssets";
import type { PackageProgress } from "../../shared/characterPackages";
import type { CharacterPackageService } from "../characters/characterPackageService";
import { diagnosticIpcMain } from "../diagnostics/ipc";
import { OperationRejected, parseRequest } from "../diagnostics/operationRejected";

const filters: Record<ActionImportFileKind, { name: string; extensions: string[] }> = {
  motion: { name: "动作文件", extensions: ["vrma", "bundle"] },
  audio: { name: "配乐", extensions: ["mp3", "wav", "ogg", "flac", "m4a", "aac", "aif", "aiff"] },
  subtitles: { name: "字幕", extensions: ["srt"] },
  camera: { name: "镜头轨道", extensions: ["glb"] },
  pack: { name: "动作包", extensions: ["zip"] },
};

async function pick(sender: WebContents, kind: ActionImportFileKind) {
  const owner = BrowserWindow.fromWebContents(sender);
  const options: Electron.OpenDialogOptions = { properties: ["openFile"], filters: [filters[kind]] };
  const result = owner ? await dialog.showOpenDialog(owner, options) : await dialog.showOpenDialog(options);
  const path = result.canceled || sender.isDestroyed() ? undefined : result.filePaths[0];
  if (path && !filters[kind].extensions.includes(extname(path).slice(1).toLowerCase()))
    throw new OperationRejected("unsupported-media", "请选择受支持的" + filters[kind].name + "。");
  return path;
}

export function registerActionLibraryHandlers(
  service: CharacterPackageService,
  owners: Map<string, { senderId: number; canceled: boolean }>,
): void {
  // Each window can submit only files it picked, and only for the selected resource type.
  const files = new WeakMap<WebContents, Map<string, { path: string; kind: ActionImportFileKind; expires: number }>>();
  diagnosticIpcMain.handle(channels.pickActionFile, async ({ sender }, value: unknown) => {
    const kind = parseRequest(actionImportFileKindSchema, value);
    const path = await pick(sender, kind);
    if (!path) return { canceled: true, token: null, fileName: null };
    let selected = files.get(sender);
    if (!selected) {
      selected = new Map();
      files.set(sender, selected);
    }
    for (const [id, file] of selected) if (file.expires < Date.now()) selected.delete(id);
    const token = randomUUID();
    selected.set(token, { path, kind, expires: Date.now() + 30 * 60_000 });
    return { canceled: false, token, fileName: basename(path) };
  });

  const resolvePicked = (sender: WebContents, token: string, kind: ActionImportFileKind) => {
    const file = files.get(sender)?.get(token);
    if (!file || file.kind !== kind || file.expires < Date.now())
      throw new OperationRejected("resource-unavailable", "文件选择已失效，请重新选择。");
    return file.path;
  };

  async function runImport<T>(sender: WebContents, requestId: string, run: (
    progress: (progress: PackageProgress) => void, canceled: () => boolean,
  ) => Promise<T>) {
    if (owners.has(requestId)) throw new OperationRejected("operation-in-progress");
    const job = { senderId: sender.id, canceled: false };
    owners.set(requestId, job);
    const cancel = () => { job.canceled = true; service.cancel(requestId); };
    sender.once("destroyed", cancel);
    try {
      return await run(progress => {
        if (!sender.isDestroyed()) sender.send(channels.progress, progress);
      }, () => job.canceled);
    } finally {
      owners.delete(requestId);
      sender.removeListener("destroyed", cancel);
    }
  }

  diagnosticIpcMain.handle(channels.importActionPack, ({ sender }, value: unknown) => {
    const { requestId, packToken } = parseRequest(importActionPackRequestSchema, value);
    const path = resolvePicked(sender, packToken, "pack");
    return runImport(sender, requestId, async (progress, canceled) => {
      if (canceled()) return [];
      const result = await service.importActionPack(path, requestId, null, progress);
      files.get(sender)?.delete(packToken);
      return result;
    });
  });

  diagnosticIpcMain.handle(channels.importSingleAction, ({ sender }, value: unknown) => {
    const input = parseRequest(importSingleActionRequestSchema, value);
    const resolve = (token: string, kind: ActionImportFileKind) => resolvePicked(sender, token, kind);
    return runImport(sender, input.requestId, async progress => {
      const result = await service.importSingleAction({
        requestId: input.requestId, characterId: input.characterId, mountToCharacter: false,
        name: input.name, description: input.description, kind: input.kind,
        ...(input.layer && { layer: input.layer }),
        ...(input.blendSeconds !== undefined && { blendSeconds: input.blendSeconds }),
        motionPath: resolve(input.motionToken, "motion"),
        ...(input.enterToken && { enterPath: resolve(input.enterToken, "motion") }),
        ...(input.exitToken && { exitPath: resolve(input.exitToken, "motion") }),
        ...(input.audioToken && { audioPath: resolve(input.audioToken, "audio") }),
        ...(input.subtitlesToken && { subtitlesPath: resolve(input.subtitlesToken, "subtitles") }),
        ...(input.cameraToken && { cameraPath: resolve(input.cameraToken, "camera") }),
      }, progress);
      const selected = files.get(sender);
      for (const token of [input.motionToken, input.enterToken, input.exitToken, input.audioToken,
        input.subtitlesToken, input.cameraToken]) if (token) selected?.delete(token);
      return result;
    });
  });
}

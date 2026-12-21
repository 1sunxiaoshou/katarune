import { app, BrowserWindow, dialog, type WebContents } from "electron";
import { readFileSync, renameSync, writeFileSync } from "node:fs";
import { stat } from "node:fs/promises";
import { dirname, isAbsolute, join } from "node:path";
import { z } from "zod";

// 共享同一个键的按钮共用上次选择的目录。
const groups = z.enum([
  "chatAttachments",   // 聊天附件
  "characterImages",   // 头像、立绘
  "characterPackages", // 安装人物包、从包创建角色
  "actionPacks",       // 动作包
  "motions",           // 主动作、进入段、退出段
  "performance",       // 配乐、字幕、镜头
  "characterExport",   // 角色导出
  "chatSave",          // 聊天文件另存为
  "diagnostics",       // 诊断导出
]);
type Group = z.infer<typeof groups>;
const directories = z.partialRecord(groups, z.string().refine(isAbsolute));
const settingsPath = () => join(app.getPath("userData"), "file-dialogs.json");

function readDirectories(): z.infer<typeof directories> {
  try {
    return directories.parse(JSON.parse(readFileSync(settingsPath(), "utf8")));
  } catch {
    return {};
  }
}

async function lastDirectory(group: Group) {
  const path = readDirectories()[group];
  if (path && (await stat(path).catch(() => null))?.isDirectory()) return path;
  return undefined;
}

function remember(group: Group, file: string | undefined) {
  if (!file || !isAbsolute(file)) return;
  try {
    const path = settingsPath();
    const current = readDirectories();
    if (current[group] === dirname(file)) return;
    current[group] = dirname(file);
    writeFileSync(path + ".tmp", JSON.stringify(current, null, 2), { mode: 0o600 });
    renameSync(path + ".tmp", path);
  } catch {
    // 偏好写入失败不应中断本次文件操作。
  }
}

export async function openFiles(group: Group, sender: WebContents | null, options: Electron.OpenDialogOptions) {
  const defaultPath = await lastDirectory(group);
  const owner = sender && BrowserWindow.fromWebContents(sender);
  const args = defaultPath ? { ...options, defaultPath } : options;
  const result = owner ? await dialog.showOpenDialog(owner, args) : await dialog.showOpenDialog(args);
  if (!result.canceled) remember(group, result.filePaths[0]);
  return result;
}

export async function saveFile(group: Group, owner: BrowserWindow | null, options: Electron.SaveDialogOptions) {
  const directory = await lastDirectory(group);
  const args = directory ? { ...options, defaultPath: join(directory, options.defaultPath ?? "") } : options;
  const result = owner ? await dialog.showSaveDialog(owner, args) : await dialog.showSaveDialog(args);
  if (!result.canceled) remember(group, result.filePath);
  return result;
}

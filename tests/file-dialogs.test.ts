import { mkdir, mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { expect, it, vi } from "vitest";

const picker = vi.hoisted(() => ({ root: "", open: vi.fn(), save: vi.fn() }));
vi.mock("electron", () => ({
  app: { getPath: () => picker.root },
  BrowserWindow: { fromWebContents: () => null },
  dialog: { showOpenDialog: picker.open, showSaveDialog: picker.save },
}));

it("remembers directories across reloads, isolates groups and falls back for missing folders", async () => {
  picker.root = await mkdtemp(join(tmpdir(), "katarune-dialogs-"));
  const folder = join(picker.root, "动作");
  try {
    await mkdir(folder);
    const dialogs = await import("../src/main/fileDialogs");
    picker.open.mockResolvedValueOnce({ canceled: false, filePaths: [join(folder, "a.vrma")] })
      .mockResolvedValue({ canceled: true, filePaths: [] });
    await dialogs.openFiles("motions", null, {});
    picker.save.mockResolvedValueOnce({ canceled: false, filePath: join(picker.root, "a.zip") })
      .mockResolvedValue({ canceled: true });
    await dialogs.saveFile("characterExport", null, { defaultPath: "a.zip" });
    vi.resetModules();
    const { openFiles, saveFile } = await import("../src/main/fileDialogs");
    await openFiles("performance", null, {});
    expect(picker.open).toHaveBeenLastCalledWith({});
    await openFiles("motions", null, {});
    await openFiles("motions", null, {});
    expect(picker.open).toHaveBeenLastCalledWith({ defaultPath: folder });
    await saveFile("characterExport", null, { defaultPath: "b.zip" });
    expect(picker.save).toHaveBeenLastCalledWith({ defaultPath: join(picker.root, "b.zip") });
    await rm(folder, { recursive: true });
    await openFiles("motions", null, {});
    expect(picker.open).toHaveBeenLastCalledWith({});
  } finally {
    await rm(picker.root, { recursive: true, force: true });
  }
});

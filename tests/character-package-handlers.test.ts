import { EventEmitter } from "node:events";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { registerCharacterPackageHandlers } from "../src/main/ipc/characterPackageHandlers";
import { registerActionLibraryHandlers } from "../src/main/ipc/actionLibraryHandlers";
import { PACKAGE_CHANNELS } from "../src/shared/characterPackages";
import { CHARACTER_ASSET_CHANNELS } from "../src/shared/characterAssets";
import type { CharacterPackageService } from "../src/main/characters/characterPackageService";
import type { AvatarService } from "../src/main/avatar/avatarService";
import type { DatabaseRuntime } from "../src/main/database/database";
const fixture = vi.hoisted(() => ({
  handlers: new Map<string, (...args: any[]) => any>(),
  picker: vi.fn(),
}));
vi.mock("electron", () => ({
  ipcMain: {
    handle: (channel: string, handler: (...args: any[]) => any) =>
      fixture.handlers.set(channel, handler),
  },
  BrowserWindow: { fromWebContents: () => null },
  dialog: { showOpenDialog: fixture.picker },
}));
const characterId = "11111111-1111-4111-8111-111111111111",
  packageId = "22222222-2222-4222-8222-222222222222",
  requestId = "33333333-3333-4333-8333-333333333333";
beforeEach(() => {
  fixture.handlers.clear();
  fixture.picker.mockReset();
});
function setup() {
  const release = vi.fn(),
    service = {
      runtime: vi.fn((id) => ({ id })),
      checkSelection: vi.fn(),
      changeOption: vi.fn(() => ({ id: packageId, options: [{ key: "eyeMask", value: "false" }] })),
      deleteSharedAction: vi.fn(),
      builtinTarget: vi.fn(),
      changeAction: vi.fn(() => ({ id: packageId, changed: true })),
      runtimeForCharacter: vi.fn(() => ({ id: packageId })),
      retain: vi.fn(() => release),
      cancel: vi.fn(),
      import: vi.fn(),
      importActionPack: vi.fn(),
      importSingleAction: vi.fn(),
      list: vi.fn(),
      detail: vi.fn(),
      remove: vi.fn(),
    };
  const db = {
    fetchCharacter: vi.fn(() => ({ packageId: "builtin:default" })),
    stageAvatarChange: vi.fn(), discardAvatarChange: vi.fn(),
    bindCharacterPackage: vi.fn(),
    setSharedAction: vi.fn(),
    setPackageOption: vi.fn(),
    enabledSharedActionIds: vi.fn(() => [requestId]),
  };
  const avatar = { beginPackageChange: vi.fn(() => vi.fn()), failDesktop: vi.fn(), activeActionsFor: vi.fn(),
    updateOptions: vi.fn(async () => {}), updateAction: vi.fn(async () => {}), switchPackage: vi.fn(async () => {}),
    status: { binding: { characterId } }, stop: vi.fn() };
  registerActionLibraryHandlers(
    service as unknown as CharacterPackageService,
    new Map(),
  );
  registerCharacterPackageHandlers(
    service as unknown as CharacterPackageService,
    db as unknown as DatabaseRuntime,
    avatar as unknown as AvatarService,
  );
  const sender = Object.assign(new EventEmitter(), {
      id: 7,
      isDestroyed: () => false,
      send: vi.fn(),
    }),
    event = { sender };
  return {
    service,
    db,
    avatar,
    release,
    event,
    invoke: (channel: string, value: unknown) =>
      fixture.handlers.get(channel)!(event, value),
  };
}
describe("character package IPC transactions", () => {
  it("updates only options and restores the live selection if persistence fails", async () => {
    const { invoke, db, avatar, release } = setup();
    const request = { characterId, packageId, key: "eyeMask", value: false };
    db.setPackageOption.mockImplementationOnce(() => { throw new Error("save failed"); });
    await expect(invoke(PACKAGE_CHANNELS.setOption, request)).rejects.toThrow();
    expect(avatar.updateOptions).toHaveBeenCalledTimes(2);
    expect(avatar.updateOptions).toHaveBeenLastCalledWith(characterId, expect.objectContaining({
      options: [{ key: "eyeMask", value: "false" }],
    }), { id: packageId });
    expect(avatar.switchPackage).not.toHaveBeenCalled();
    expect(release).toHaveBeenCalledOnce();
    await expect(invoke(PACKAGE_CHANNELS.setOption, request)).resolves.toEqual({ success: true });
    expect(db.setPackageOption).toHaveBeenLastCalledWith(request);
  });
  it("imports once from the picking window without mounting or revealing a path", async () => {
    const { invoke, service, event } = setup();
    fixture.picker.mockResolvedValue({ canceled: false, filePaths: ["motions/wave.vrma"] });
    const channels = CHARACTER_ASSET_CHANNELS;
    const picked = await invoke(channels.pickActionFile, "motion");
    expect(picked).toEqual({ canceled: false, token: expect.any(String), fileName: "wave.vrma" });
    const input = { requestId, characterId, name: "挥手", description: "见面打招呼", kind: "oneShot", motionToken: picked.token };
    const other = Object.assign(new EventEmitter(), { id: 9 });
    await expect(fixture.handlers.get(channels.importSingleAction)!({ sender: other }, input)).rejects.toThrow(/失效/);
    await expect(invoke(channels.importSingleAction, { ...input, audioToken: picked.token })).rejects.toThrow(/失效/);
    expect(service.importSingleAction).not.toHaveBeenCalled();
    await invoke(channels.importSingleAction, input);
    expect(service.importSingleAction).toHaveBeenCalledWith(expect.objectContaining({
      motionPath: "motions/wave.vrma",
    }), expect.any(Function));
    await expect(invoke(channels.importSingleAction, input)).rejects.toThrow(/失效/);
    expect(event.sender.listenerCount("destroyed")).toBe(0);
  });

  it("imports an action pack once from the picking window via packToken", async () => {
    const { invoke, service } = setup();
    fixture.picker.mockResolvedValue({ canceled: false, filePaths: ["packs/daily.zip"] });
    const channels = CHARACTER_ASSET_CHANNELS;
    const picked = await invoke(channels.pickActionFile, "pack");
    expect(picked).toEqual({ canceled: false, token: expect.any(String), fileName: "daily.zip" });
    service.importActionPack.mockResolvedValueOnce([]);
    await invoke(channels.importActionPack, { requestId, packToken: picked.token });
    expect(service.importActionPack).toHaveBeenCalledWith("packs/daily.zip", requestId, expect.any(Function));
    await expect(invoke(channels.importActionPack, { requestId, packToken: picked.token })).rejects.toThrow(/失效/);
  });

  it("revokes a shared action from the active character before deleting all references", async () => {
    const { invoke, avatar, service } = setup();
    await invoke(CHARACTER_ASSET_CHANNELS.deleteAction, requestId);
    expect(service.changeAction).toHaveBeenCalledWith({ id: packageId }, { actionId: requestId, enabled: false });
    expect(avatar.updateAction.mock.invocationCallOrder[0]).toBeLessThan(
      service.deleteSharedAction.mock.invocationCallOrder[0]!,
    );
    expect(avatar.switchPackage).not.toHaveBeenCalled();
  });

  it("keeps the old actions on rejection and restores their grants on commit failure", async () => {
    const { invoke, avatar, db, service, release } = setup();
    const change = { characterId, packageId, actionId: requestId, enabled: true };
    avatar.updateAction.mockRejectedValueOnce(new Error("unplayable"));
    await expect(invoke(CHARACTER_ASSET_CHANNELS.toggleAction, change)).rejects.toThrow();
    expect(db.setSharedAction).not.toHaveBeenCalled();
    expect(service.changeAction).toHaveBeenCalledWith({ id: packageId }, change);
    db.setSharedAction.mockImplementationOnce(() => { throw new Error("cannot save"); });
    await expect(invoke(CHARACTER_ASSET_CHANNELS.toggleAction, change)).rejects.toThrow();
    expect(avatar.switchPackage).not.toHaveBeenCalled();
    expect(avatar.updateAction).toHaveBeenLastCalledWith(characterId, expect.anything(), { id: packageId }, requestId);
    expect(release).toHaveBeenCalledTimes(2);
  });

  it("closes the affected Player if both saving and restoring the prior grants fail", async () => {
    const { invoke, avatar, db } = setup();
    db.setSharedAction.mockImplementationOnce(() => { throw new Error("cannot save"); });
    avatar.updateAction.mockResolvedValueOnce(undefined).mockRejectedValueOnce(new Error("cannot restore"));
    await expect(invoke(CHARACTER_ASSET_CHANNELS.toggleAction, {
      characterId, packageId, actionId: requestId, enabled: true,
    })).rejects.toThrow();
    expect(avatar.failDesktop).toHaveBeenCalledOnce();
  });

  it("saves only after Unity accepts and releases both resource leases", async () => {
    const { invoke, avatar, db, release } = setup();
    await invoke(PACKAGE_CHANNELS.bind, { characterId, packageId });
    expect(avatar.switchPackage).toHaveBeenCalledWith(characterId, {
      id: packageId,
    });
    expect(db.bindCharacterPackage.mock.invocationCallOrder[0]).toBeGreaterThan(
      avatar.switchPackage.mock.invocationCallOrder[0]!,
    );
    expect(release).toHaveBeenCalledTimes(2);
  });
  it("rejects null bindings before switching or saving", async () => {
    const { invoke, avatar, db } = setup();
    await expect(invoke(PACKAGE_CHANNELS.bind, { characterId, packageId: null })).rejects.toThrow();
    expect(avatar.switchPackage).not.toHaveBeenCalled();
    expect(db.bindCharacterPackage).not.toHaveBeenCalled();
  });
  it("does not persist a rejected Unity candidate", async () => {
    const { invoke, avatar, db, release } = setup();
    avatar.switchPackage.mockRejectedValueOnce(new Error("bad model"));
    await expect(
      invoke(PACKAGE_CHANNELS.bind, { characterId, packageId }),
    ).rejects.toThrow("操作失败，请稍后重试。");
    expect(db.bindCharacterPackage).not.toHaveBeenCalled();
    expect(release).toHaveBeenCalledTimes(2);
  });
  it("restores the actual previous assembly when saving the binding fails", async () => {
    const { invoke, avatar, db, release, service } = setup();
    service.runtimeForCharacter.mockReturnValueOnce({ id: "previous-package" });
    db.bindCharacterPackage.mockImplementationOnce(() => {
      throw Object.assign(new Error("disk full"), { code: "ENOSPC" });
    });
    await expect(
      invoke(PACKAGE_CHANNELS.bind, { characterId, packageId }),
    ).rejects.toThrow("磁盘空间不足，请清理后重试。");
    expect(avatar.switchPackage).toHaveBeenNthCalledWith(2, characterId, {
      id: "previous-package",
    });
    expect(release).toHaveBeenCalledTimes(2);
  });
  it("cancels even while the file picker is still open", async () => {
    const { invoke, service } = setup();
    let select!: (value: unknown) => void;
    fixture.picker.mockReturnValue(
      new Promise((resolve) => {
        select = resolve;
      }),
    );
    const pending = invoke(PACKAGE_CHANNELS.import, { requestId });
    await invoke(PACKAGE_CHANNELS.cancel, { requestId });
    select({ canceled: false, filePaths: ["pack.zip"] });
    expect(await pending).toEqual({ canceled: true, package: null });
    expect(service.import).not.toHaveBeenCalled();
  });
  it("rejects cancellation from a different window and cancels a destroyed sender", async () => {
    const { invoke, service, event } = setup();
    let select!: (value: unknown) => void;
    fixture.picker.mockReturnValue(
      new Promise((resolve) => {
        select = resolve;
      }),
    );
    const pending = invoke(PACKAGE_CHANNELS.import, { requestId });
    await expect(fixture.handlers.get(PACKAGE_CHANNELS.cancel)!(
      { sender: { id: 8 } },
      { requestId },
    )).rejects.toThrow("原因码：ownership-mismatch");
    expect(service.cancel).not.toHaveBeenCalled();
    event.sender.emit("destroyed");
    select({ canceled: false, filePaths: ["pack.zip"] });
    expect(await pending).toEqual({ canceled: true, package: null });
    expect(service.cancel).toHaveBeenCalledWith(requestId);
  });
});

import { CharacterPackageService } from "./characters/characterPackageService";
import { registerCharacterAssetHandlers } from "./ipc/characterAssetHandlers";
import { registerCharacterPackageHandlers } from "./ipc/characterPackageHandlers";
import { AvatarDesktopWindows } from "./avatar/avatarDesktopWindows";
import { setAvatarChatWindow } from "./ipc/avatarHandlers";
import { AvatarService } from "./avatar/avatarService";
import { registerAsrHandlers } from './ipc/asrHandlers';
import type { AsrService } from './speech/asrService';
import { join } from "node:path";
import { app, BrowserWindow, dialog, Menu, net, safeStorage, shell } from "electron";
import { createAiRuntime, type AiRuntime } from "./ai/runtime";
import {
  validateModelMetadata,
  validateModelSettings,
  validateProviderSettings,
} from "./ai/providerDefinitions";
import { kataruneAiToolkit } from "./ai/toolkit";
import { registerAssetProtocol, registerAssetScheme } from "./assets/assetProtocol";
import { createAssetService } from "./assets/assetService";
import { loadDefaultCharacterConfig } from "./characters/defaultCharacter";
import { openDatabase, type DatabaseRuntime } from "./database/database";
import { registerIpcHandlers } from "./ipc/registerIpcHandlers";
import { createDiaryService } from "./memory/diaryService";
import { createCredentialStore } from "./security/credentialStore";
import { SpeechRequestRegistry } from "./speech/speechRequestRegistry";
import { createTtsCache } from "./speech/ttsCache";
import { createSpeechService } from "./speech/ttsService";
import { createSpeechArtifactCache } from "./speech/speechArtifactCache";
import { createSpeechTemporaryDirectory } from "./speech/speechTemporaryDirectory";
import { registerWindowThemeHandler } from "./windowTheme";
import { initializeDiagnostics, diagnostic } from "./diagnostics/logger";
import { registerDiagnosticsHandlers } from "./diagnostics/handlers";
import { LiveService } from "./live/liveService";
import { DouyinBrowserLogin } from "./live/douyinBrowserLogin";
import { LiveMedia } from "./live/media";
import { registerLiveHandlers } from "./ipc/liveHandlers";
import { AgentToolsService } from "./ai/agentTools";
import { McpService } from "./mcp/mcpService";
import { registerAgentToolHandlers } from "./ipc/agentToolHandlers";
import { APP_UPDATE_CHANNELS, appUpdateStateSchema } from "../shared/appUpdates";
import { registerAppUpdateHandlers } from "./ipc/appUpdateHandlers";
import { AppUpdateService } from "./updates/appUpdateService";
import { createWindowsUpdater } from "./updates/windowsUpdater";

let mainWindow: BrowserWindow | undefined;
let desktopWindows: AvatarDesktopWindows | undefined;
let desktopShutdown: Promise<void> | undefined;
let avatarService: AvatarService | undefined;
let characterPackageService: CharacterPackageService | undefined;
let asrService: AsrService | undefined;
let liveService: LiveService | undefined;
let agentToolsService: AgentToolsService | undefined;
let mcpService: McpService | undefined;
let mcpShutdown: Promise<void> | undefined;
let mcpShutdownDone = false;
let liveShutdownDone = false;

if (!app.isPackaged) {
  app.setPath("userData", `${app.getPath("userData")}-development`);
}

const windowsUpdater = createWindowsUpdater();
if (windowsUpdater) {
  // An installed copy owns a single installer cache and update lifecycle.
  if (!app.requestSingleInstanceLock()) app.exit(0);
  app.on("second-instance", () => {
    if (mainWindow?.isMinimized()) mainWindow.restore();
    mainWindow?.show();
    mainWindow?.focus();
  });
}

const appUpdates = new AppUpdateService(windowsUpdater, state => {
  if (mainWindow && !mainWindow.isDestroyed() && !mainWindow.webContents.isDestroyed()) {
    mainWindow.webContents.send(APP_UPDATE_CHANNELS.changed, appUpdateStateSchema.parse(state));
  }
}, (operation, error) => { diagnostic("warn", `app-update.${operation}.failed`, {}, error); }, () => app.quit());

const diagnostics = initializeDiagnostics(join(app.getPath("userData"), "logs", "diagnostics"), app.getVersion());
registerDiagnosticsHandlers(diagnostics);
let exiting = false;
function fatal(event: string, error: unknown) {
  if (exiting) { app.exit(1); return; }
  exiting = true;
  diagnostic("fatal", event, {}, error);
  void diagnostics.close(false).finally(() => app.exit(1));
  setTimeout(() => app.exit(1), 1800).unref();
}
process.on("uncaughtException", error => fatal("app.uncaught-exception", error));
process.on("unhandledRejection", error => fatal("app.unhandled-rejection", error));
app.on("child-process-gone", (_event, details) => diagnostic(details.reason === "clean-exit" || details.reason === "killed" ? "info" : "error", "app.child-process-gone", { exitCode: details.exitCode, reason: details.reason, processKind: details.type === "GPU" ? "gpu" : details.type === "Utility" ? "utility" : "other" }));
registerAssetScheme();

function createMainWindow(): BrowserWindow {
  const window = new BrowserWindow({
    width: 1080,
    height: 720,
    minWidth: 760,
    minHeight: 520,
    show: false,
    icon: app.isPackaged
      ? join(__dirname, "../renderer/katarune-logo.png")
      : join(app.getAppPath(), "resources", "katarune-logo.png"),
    backgroundColor: "#ffffff",
    ...(process.platform === "win32" ? {
      accentColor: "#ffffff",
      titleBarStyle: "hidden",
      titleBarOverlay: { color: "#ffffff", symbolColor: "#1a1c1f", height: 36 },
    } : {}),
    webPreferences: {
      preload: join(__dirname, "../preload/index.cjs"),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      backgroundThrottling: false,
    },
  });

  window.once("ready-to-show", () => {
    window.show();
    // Windows can inherit SW_HIDE from the launching terminal on the first show.
    if (!window.isVisible()) window.show();
  });

  window.webContents.setWindowOpenHandler(({ url }) => {
    if (url.startsWith("https://")) {
      void shell.openExternal(url);
    }

    return { action: "deny" };
  });

  window.webContents.on("will-navigate", (event) => {
    event.preventDefault();
  });

  if (!app.isPackaged) {
    window.webContents.on("before-input-event", (event, input) => {
      if (input.type !== "keyDown") return;
      const isF12 = input.key === "F12" && !input.control && !input.alt && !input.meta;
      const isInspectorShortcut =
        input.key.toLowerCase() === "i" &&
        ((input.control && input.shift && !input.alt && !input.meta) ||
          (input.meta && input.alt && !input.control && !input.shift));
      if (!isF12 && !isInspectorShortcut) return;
      event.preventDefault();
      window.webContents.toggleDevTools();
    });
  }

  const rendererUrl = process.env.ELECTRON_RENDERER_URL;
  if (rendererUrl !== undefined) {
    void window.loadURL(rendererUrl);
  } else {
    void window.loadFile(join(__dirname, "../renderer/index.html"));
  }

  mainWindow = window;
  setAvatarChatWindow(window);
  window.on("closed", () => { mainWindow = undefined; if (process.platform !== "darwin") app.quit(); });
  return window;
}

let databaseRuntime: DatabaseRuntime | undefined;
let aiRuntime: AiRuntime | undefined;
let speechRequests: SpeechRequestRegistry | undefined;
let diaryService: ReturnType<typeof createDiaryService> | undefined;

void app.whenReady().then(async () => {
  const characterResourcesPath = app.isPackaged
    ? join(process.resourcesPath, "characters")
    : join(app.getAppPath(), "resources", "characters");
  const defaultCharacterConfig = loadDefaultCharacterConfig(characterResourcesPath);
  const assetService = createAssetService({
    userDataPath: app.getPath("userData"),
    characterResourcesPath,
  });
  databaseRuntime = openDatabase({
    userDataPath: app.getPath("userData"),
    appPath: app.getAppPath(),
    characterResourcesPath,
    configValidator: {
      validateModelMetadata,
      validateModelSettings,
      validateProviderSettings,
    },
  });
  diagnostic("info", "database.opened");
  assetService.reconcile(databaseRuntime, defaultCharacterConfig);
  assetService.cleanupUnreferencedChatAttachments(databaseRuntime);
  return Promise.all([
    createCredentialStore({
      userDataPath: app.getPath("userData"),
      cipher: {
        isEncryptionAvailable: () => safeStorage.isAsyncEncryptionAvailable(),
        encryptString: (value) => safeStorage.encryptStringAsync(value),
        decryptString: (value) => safeStorage.decryptStringAsync(value),
      },
    }),
    Promise.resolve(assetService),
  ]);
}).then(async ([credentialStore, assetService]) => {
  if (databaseRuntime === undefined) {
    throw new Error("Database runtime was not initialized.");
  }
  Menu.setApplicationMenu(null);
  aiRuntime = await createAiRuntime({ database: databaseRuntime, credentialStore });
  let ttsCache = createTtsCache({
    directory: join(app.getPath("userData"), "tts-cache"),
  });
  try {
    await ttsCache.initialize();
  } catch (error) {
    diagnostic("warn", "tts.cache-unavailable", { outcome: "degraded" }, error);
    ttsCache = {
      initialize: async () => undefined,
      get: async () => null,
      put: async () => undefined,
    };
  }
  const speechService = createSpeechService({
    artifactCache: createSpeechArtifactCache(join(app.getPath("userData"), "tts-cache")),
    profileDirectory: join(app.getPath("userData"), "speech-profiles"),
    database: databaseRuntime,
    aiRuntime,
    cache: ttsCache,
  });
  registerAssetProtocol(databaseRuntime, assetService);
  registerWindowThemeHandler(() => mainWindow);
  avatarService = new AvatarService(
    app.isPackaged ? join(process.resourcesPath, "avatar", "KataruneAvatar.exe")
      : join(app.getAppPath(), "unity", "KataruneAvatar", "Builds", "Windows", "KataruneAvatar.exe"),
    join(app.getPath("userData"), "avatar-runtime"),
    () => desktopWindows?.microphoneEnabled ?? false,
  );
  const builtinPackageRoot = app.isPackaged
    ? join(process.resourcesPath, "characters", "default-package")
    : join(app.getAppPath(), "resources", "characters", "default-package");
  characterPackageService = new CharacterPackageService(databaseRuntime, assetService, app.getPath("userData"),
    builtinPackageRoot,
    (pack, signal, convertedVrmPath, onConverted) => avatarService!.validatePackage(pack, signal, convertedVrmPath, onConverted),
    app.isPackaged ? undefined : join(app.getAppPath(), ".test-dist", "native-characters"),
    {
      current: () => avatarService!.status.binding?.characterId,
      switchPackage: (id, pack) => avatarService!.switchPackage(id, pack),
      stop: () => avatarService!.stop(),
    },
    async (name, previous) => (await dialog.showMessageBox({
      type: "warning", title: "导入原生角色",
      message: previous ? `用「${name}」覆盖「${previous}」？` : `安装「${name}」？`,
      detail: (previous ? "所有使用此角色包的伙伴都会同步更新。\n" : "") +
        "此包可能包含自定义着色器。应用不验证发布者身份，请仅安装来自可信来源的文件。",
      buttons: ["取消", previous ? "信任并覆盖" : "信任并安装"], cancelId: 0, defaultId: 0,
    })).response === 1);
  await characterPackageService.initialize();
  avatarService.configurePackages(characterId => characterPackageService!.runtimeForCharacter(characterId));
  registerCharacterPackageHandlers(characterPackageService, databaseRuntime, avatarService);
  registerCharacterAssetHandlers(characterPackageService, databaseRuntime);
  avatarService.configureSpeech(speechService,
    await createSpeechTemporaryDirectory(join(app.getPath("userData"), "speech-playback")));
  diaryService = createDiaryService({ database: databaseRuntime, aiRuntime });
  const liveMedia = new LiveMedia(app.isPackaged ? join(process.resourcesPath, "live-media") : join(app.getAppPath(), "resources", "live-media"), join(app.getPath("userData"), "live-runtime"));
  liveService = new LiveService({ database: databaseRuntime, credentials: credentialStore, aiRuntime, avatar: avatarService, media: liveMedia,
    douyinLoginBrowser: () => new DouyinBrowserLogin(),
    fetcher: (input, init) => net.fetch(typeof input === "string" || input instanceof URL ? String(input) : input.url, { ...init, credentials: "omit" }) });
  agentToolsService = new AgentToolsService(join(app.getPath("userData"), "workspaces"), databaseRuntime, assetService);
  mcpService = new McpService(databaseRuntime, credentialStore);
  speechRequests = registerIpcHandlers(
    databaseRuntime,
    aiRuntime,
    credentialStore,
    assetService,
    speechService,
    avatarService,
    () => { void diaryService?.runPending(); },
    liveService,
    agentToolsService,
    mcpService,
  );
  registerAgentToolHandlers(agentToolsService);
  registerAppUpdateHandlers(appUpdates, () => mainWindow);
  asrService = registerAsrHandlers(databaseRuntime, avatarService);
  createMainWindow();
  registerLiveHandlers(liveService, liveMedia, mainWindow!);
  diaryService.start();
  desktopWindows = new AvatarDesktopWindows(avatarService, app.getPath("userData"), () => mainWindow);

  app.on("activate", () => {
    if (!mainWindow || mainWindow.isDestroyed()) {
      createMainWindow();
    }
  });
}).catch((error: unknown) => {
  fatal("app.initialization-failed", error);
});

app.on("before-quit", event => {
  if (mcpService && !mcpShutdownDone) {
    event.preventDefault();
    mcpShutdown ??= mcpService.close().finally(() => { mcpShutdownDone = true; app.quit(); });
    return;
  }
  if (liveService && !liveShutdownDone) {
    event.preventDefault();
    void liveService.stop(false).finally(() => { liveShutdownDone = true; app.quit(); });
    return;
  }
  if (desktopWindows) {
    event.preventDefault();
    desktopShutdown ??= desktopWindows.dispose().finally(() => { desktopWindows = undefined; app.quit(); });
    return;
  }
  diaryService?.dispose();
  agentToolsService?.cancel();
  asrService?.dispose();
  avatarService?.stop();
  speechRequests?.cancelAll();
  speechRequests = undefined;
  void kataruneAiToolkit.close().catch((error: unknown) => {
    diagnostic("warn", "app.toolkit-close-failed", {}, error);
  });
  characterPackageService?.dispose();
  databaseRuntime?.close();
  databaseRuntime = undefined;
});

app.on("will-quit", event => {
  event.preventDefault();
  if (exiting) return;
  exiting = true;
  let finished = false;
  const finish = () => {
    if (finished) return;
    finished = true;
    try { appUpdates.installOnQuit(); }
    finally { setImmediate(() => app.exit(0)); }
  };
  void diagnostics.close(true).finally(finish);
  setTimeout(finish, 1800).unref();
});

app.on("window-all-closed", () => {
  if (process.platform !== "darwin") {
    app.quit();
  }
});

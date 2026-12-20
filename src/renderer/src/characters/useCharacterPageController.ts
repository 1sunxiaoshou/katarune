import {
  useCallback,
  useEffect,
  useRef,
  useState,
} from "react";
import {
  type Character,
  type ModelConfig,
  type ProviderConfig,
  type UpdateCharacterRequest,
} from "../../../shared/ipc";
import type { CharacterPackage, PackageProgress } from "../../../shared/characterPackages";
import { notify } from "../notifications";
import { ipcErrorMessage } from "@/lib/ipcErrorMessage";
import {
  NEW_CHARACTER_NAME,
  type CharacterDeleteCandidate,
} from "./CharacterEditor";
import { useCharacterSession } from "./CharacterSessionProvider";

interface UseCharacterPageControllerOptions {
  readonly onClose: () => void;
  readonly onOpenSettings: () => void;
}

export function useCharacterPageController({
  onClose,
  onOpenSettings,
}: UseCharacterPageControllerOptions) {
  const {
    activeCharacter,
    deleteCharacter: deleteCharacterSession,
    setActiveCharacter,
  } = useCharacterSession();
  const [characters, setCharacters] = useState<readonly Character[]>([]);
  const [creating, setCreating] = useState(false);
  const [models, setModels] = useState<readonly ModelConfig[]>([]);
  const [providers, setProviders] = useState<readonly ProviderConfig[]>([]);
  const [availableModelIds, setAvailableModelIds] = useState<
    ReadonlySet<string>
  >(new Set());
  const [packages, setPackages] = useState<readonly CharacterPackage[]>([]);
  const [importTask, setImportTask] = useState<"character" | "package" | null>(null);
  const [importSteps, setImportSteps] = useState<PackageProgress[]>([]);
  const [importOutcome, setImportOutcome] = useState<
    { kind: "failed"; message: string } | { kind: "cancelled" } | null
  >(null);
  const [importCancelling, setImportCancelling] = useState(false);
  const hasImportProgressRef = useRef(false);
  const [exportingCharacterId, setExportingCharacterId] = useState<string | null>(null);
  const [busyAssetMutation, setBusyAssetMutation] = useState(false);
  const importingCharacter = importTask !== null;
  const pendingImport = useRef<{ requestId: string; kind: "character" | "package" } | null>(null);
  const mountedRef = useRef(true);
  const [selectedId, setSelectedId] = useState<string>(
    activeCharacter.id,
  );
  const [focusNameId, setFocusNameId] = useState<string | null>(null);
  const [deleteCandidate, setDeleteCandidate] =
    useState<CharacterDeleteCandidate | null>(null);
  const [error, setError] = useState<string | null>(null);

  const refreshPackages = useCallback(async (): Promise<void> => {
    const installed = await window.katarune.listCharacterPackages();
    if (mountedRef.current) setPackages(installed);
  }, []);

  const refreshImportedPackage = useCallback(async (packageId?: string) => {
    const [result] = await Promise.all([window.katarune.listCharacters(), refreshPackages()]);
    if (!mountedRef.current) return;
    setCharacters(result.characters);
    if (packageId && activeCharacter.usesPackage && activeCharacter.packageId === packageId)
      await setActiveCharacter(activeCharacter.id);
  }, [activeCharacter, refreshPackages, setActiveCharacter]);

  const cancelPendingImport = useCallback(async () => {
    const task = pendingImport.current;
    if (!task) return;
    const request = { requestId: task.requestId };
    if (task.kind === "package") await window.katarune.cancelCharacterPackageImport(request);
    else await window.katarune.cancelCharacterPackageFileImport(request);
  }, []);

  useEffect(() => {
    mountedRef.current = true;
    let active = true;
    void Promise.all([
      window.katarune.listCharacters(),
      window.katarune.listModelConfigs(),
      window.katarune.listProviderConfigs(),
      window.katarune.listAvailableModels(),
      window.katarune.listCharacterPackages(),
    ])
      .then(
        ([
          characterResult,
          modelResult,
          providerResult,
          speechModels,
          loadedPackages,
        ]) => {
          if (!active) return;
          setCharacters(characterResult.characters);
          setModels(modelResult.modelConfigs);
          setProviders(providerResult.providerConfigs);
          setAvailableModelIds(
            new Set(speechModels.modelConfigIds),
          );
          setPackages(loadedPackages);
          const activeExists = characterResult.characters.some(
            (character) => character.id === activeCharacter.id,
          );
          if (
            !activeExists &&
            characterResult.characters[0] !== undefined
          ) {
            setSelectedId(characterResult.characters[0].id);
          }
        },
      )
      .catch((loadError: unknown) => {
        if (active) {
          setError(
            loadError instanceof Error
              ? loadError.message
              : "无法读取角色配置。",
          );
        }
      });
    const onProgress = (progress: PackageProgress) => {
      if (active && progress.requestId === pendingImport.current?.requestId) {
        hasImportProgressRef.current = true;
        setImportSteps((steps) => steps.at(-1)?.phase === progress.phase
          ? [...steps.slice(0, -1), progress]
          : [...steps, progress]);
      }
    };
    const unsubscribeCharacter = window.katarune.onCharacterAssetProgress(onProgress);
    const unsubscribePackage = window.katarune.onCharacterPackageProgress(onProgress);
    return () => {
      active = false;
      mountedRef.current = false;
      unsubscribeCharacter();
      unsubscribePackage();
      void cancelPendingImport().catch(() => {});
    };
  }, [activeCharacter.id, cancelPendingImport]);

  const selectedCharacter =
    characters.find((character) => character.id === selectedId) ??
    characters[0];

  const createCharacter = useCallback(async (): Promise<void> => {
    if (creating) return;
    setCreating(true);
    try {
      const created = await window.katarune.createCharacter({
        name: NEW_CHARACTER_NAME,
        modelConfigId: null,
        speechModelConfigId: null,
        speechVoice: null,
        useDefaultSpeechModel: true,
        useDefaultSpeechVoice: true,
        systemPrompt: "",
      });
      setCharacters((current) => [...current, created]);
      setSelectedId(created.id);
      setFocusNameId(created.id);
      void refreshPackages();
    } catch (createError) {
      notify({
        channel: "toast",
        level: "error",
        message:
          createError instanceof Error
            ? createError.message
            : "新建角色失败，请重试。",
        dedupeKey: "character-create",
      });
    } finally {
      setCreating(false);
    }
  }, [creating, refreshPackages]);

  const selectCharacter = useCallback(
    async (id: string): Promise<boolean> => {
      if (id !== selectedId) setSelectedId(id);
      return true;
    },
    [selectedId],
  );

  const requestCharacterDelete = useCallback(
    async (character: Character): Promise<void> => {
      if (characters.length <= 1) return;
      try {
        const result = await window.katarune.listThreads({
          characterId: character.id,
        });
        setDeleteCandidate({
          character,
          threadCount: result.threads.length,
        });
      } catch (listError) {
        notify({
          channel: "toast",
          level: "error",
          message:
            listError instanceof Error
              ? listError.message
              : "无法读取角色的会话数量，请重试。",
          dedupeKey: `character-delete-preflight:${character.id}`,
        });
      }
    },
    [characters.length],
  );

  const confirmCharacterDelete =
    useCallback(async (): Promise<void> => {
      if (deleteCandidate === null) return;
      const deletedId = deleteCandidate.character.id;
      const result = await deleteCharacterSession(deletedId);
      setCharacters((current) =>
        current.filter((character) => character.id !== deletedId),
      );
      setSelectedId((current) =>
        current === deletedId
          ? result.replacementCharacter.id
          : current,
      );
      setFocusNameId((current) =>
        current === deletedId ? null : current,
      );
      void refreshPackages();
      notify({
        level: "success",
        message: "角色已删除。",
        dedupeKey: `character-deleted:${deletedId}`,
      });
    }, [
      deleteCandidate,
      deleteCharacterSession,
      refreshPackages,
    ]);

  const updateCharacter = useCallback(
    async (request: UpdateCharacterRequest): Promise<Character> => {
      const updated = await window.katarune.updateCharacter(request);
      setCharacters((current) =>
        current.map((character) =>
          character.id === updated.id ? updated : character,
        ),
      );
      return updated;
    },
    [],
  );

  const applyUpdatedCharacter = useCallback(
    async (updated: Character): Promise<void> => {
      if (!mountedRef.current) return;
      setCharacters((current) =>
        current.map((character) =>
          character.id === updated.id ? updated : character,
        ),
      );
      if (activeCharacter.id === updated.id) {
        await setActiveCharacter(updated.id);
      }
    },
    [activeCharacter.id, setActiveCharacter],
  );

  const runAssetMutation = useCallback(
    async (
      dedupeKey: string,
      fallbackMessage: string,
      operation: () => Promise<void>,
    ): Promise<void> => {
      if (busyAssetMutation) return;
      setBusyAssetMutation(true);
      try {
        await operation();
      } catch (mutationError) {
        notify({
          channel: "toast",
          level: "error",
          message:
            mutationError instanceof Error
              ? mutationError.message
              : fallbackMessage,
          dedupeKey,
        });
      } finally {
        if (mountedRef.current) setBusyAssetMutation(false);
      }
    },
    [busyAssetMutation],
  );

  const bindPackage = useCallback(
    (characterId: string, packageId: string | null) =>
      runAssetMutation("bind-package", "切换人物包失败，已保留原形象。", async () => {
        const updated = await window.katarune.bindCharacterPackage({ characterId, packageId });
        await applyUpdatedCharacter(updated);
        await refreshPackages();
      }),
    [applyUpdatedCharacter, refreshPackages, runAssetMutation],
  );

  const removePackage = useCallback(
    async (id: string) => {
      await window.katarune.deleteCharacterPackage({ id });
      await refreshPackages();
    },
    [refreshPackages],
  );

  const replaceCharacterPortrait = useCallback(
    (characterId: string): Promise<void> =>
      runAssetMutation(`replace-portrait:${characterId}`, "更换立绘失败，请重试。", async () => {
        const result = await window.katarune.replaceCharacterPortrait({ characterId });
        if (result.canceled || !result.character) return;
        await applyUpdatedCharacter(result.character);
      }),
    [applyUpdatedCharacter, runAssetMutation],
  );

  const clearCharacterPortrait = useCallback(
    (characterId: string): Promise<void> =>
      runAssetMutation(`clear-portrait:${characterId}`, "重置立绘失败，请重试。", async () => {
        const updated = await window.katarune.clearCharacterPortrait({ characterId });
        await applyUpdatedCharacter(updated);
      }),
    [applyUpdatedCharacter, runAssetMutation],
  );

  const replaceCharacterThumbnail = useCallback(
    (characterId: string): Promise<void> =>
      runAssetMutation(`replace-thumbnail:${characterId}`, "更换头像失败，请重试。", async () => {
        const result = await window.katarune.replaceCharacterThumbnail({ characterId });
        if (result.canceled || !result.character) return;
        await applyUpdatedCharacter(result.character);
      }),
    [applyUpdatedCharacter, runAssetMutation],
  );

  const clearCharacterThumbnail = useCallback(
    (characterId: string): Promise<void> =>
      runAssetMutation(`clear-thumbnail:${characterId}`, "重置头像失败，请重试。", async () => {
        const updated = await window.katarune.clearCharacterThumbnail({ characterId });
        await applyUpdatedCharacter(updated);
      }),
    [applyUpdatedCharacter, runAssetMutation],
  );

  const dismissImport = useCallback(() => {
    setImportTask(null);
    setImportSteps([]);
    setImportOutcome(null);
    setImportCancelling(false);
  }, []);

  const finishImport = useCallback((outcome: typeof importOutcome) => {
    pendingImport.current = null;
    if (!mountedRef.current) return;
    setImportCancelling(false);
    if (outcome?.kind === "failed" || (outcome && hasImportProgressRef.current)) {
      setImportOutcome(outcome);
    } else {
      dismissImport();
    }
  }, [dismissImport]);

  const importCharacter = useCallback(async (): Promise<void> => {
    if (importTask !== null || busyAssetMutation) return;
    const requestId = crypto.randomUUID();
    pendingImport.current = { requestId, kind: "character" };
    setImportTask("character");
    hasImportProgressRef.current = false;
    let outcome: typeof importOutcome = null;
    try {
      const result = await window.katarune.importCharacterFromPackage({ requestId });
      if (!mountedRef.current) return;
      if (result.canceled || !result.character) {
        outcome = { kind: "cancelled" };
        return;
      }
      const created = result.character;
      setSelectedId(created.id);
      await refreshImportedPackage(created.packageId);
      notify({
        channel: "toast",
        level: "success",
        message: `已导入角色「${created.name}」。`,
        dedupeKey: `character-import:${created.id}`,
      });
    } catch (importError) {
      outcome = { kind: "failed", message: ipcErrorMessage(importError, "导入角色失败，请重试。") };
    } finally {
      finishImport(outcome);
    }
  }, [busyAssetMutation, finishImport, importTask, refreshImportedPackage]);

  const installPackage = useCallback(async () => {
    if (importTask !== null || busyAssetMutation) return;
    const requestId = crypto.randomUUID();
    pendingImport.current = { requestId, kind: "package" };
    setImportTask("package");
    hasImportProgressRef.current = false;
    let outcome: typeof importOutcome = null;
    try {
      const result = await window.katarune.importCharacterPackage({ requestId });
      if (!mountedRef.current) return;
      if (result.canceled || !result.package) {
        outcome = { kind: "cancelled" };
        return;
      }
      await refreshImportedPackage(result.package.id);
      notify({
        channel: "toast",
        level: "success",
        message: result.package.referenceCount > 0
          ? `人物包「${result.package.manifest.name}」已安装，绑定的伙伴将共用此包。`
          : `人物包「${result.package.manifest.name}」已安装，选择即可使用。`,
        dedupeKey: "package-install:" + result.package.id,
      });
    } catch (error) {
      outcome = { kind: "failed", message: ipcErrorMessage(error, "安装人物包失败，请重试。") };
    } finally {
      finishImport(outcome);
    }
  }, [busyAssetMutation, finishImport, importTask, refreshImportedPackage]);

  const cancelImportCharacter = useCallback((): void => {
    const task = pendingImport.current;
    if (!task || importCancelling) return;
    setImportCancelling(true);
    void cancelPendingImport().catch(() => {
      if (pendingImport.current !== task) return;
      setImportCancelling(false);
      notify({ channel: "toast", level: "error", message: "无法取消导入，请重试。" });
    });
  }, [cancelPendingImport, importCancelling]);

  const exportCharacter = useCallback(
    async (characterId: string): Promise<void> => {
      if (exportingCharacterId !== null || importingCharacter) return;
      setExportingCharacterId(characterId);
      try {
        const result = await window.katarune.exportCharacterToPackage({ characterId });
        if (!mountedRef.current || result.canceled) return;
        notify({
          channel: "toast",
          level: "success",
          message: "角色包已导出。",
          dedupeKey: `character-export:${characterId}`,
        });
      } catch (exportError) {
        if (mountedRef.current) {
          notify({
            channel: "toast",
            level: "error",
            message:
              exportError instanceof Error
                ? exportError.message
                : "导出角色包失败，请重试。",
            dedupeKey: `character-export-error:${characterId}`,
          });
        }
      } finally {
        if (mountedRef.current) setExportingCharacterId(null);
      }
    },
    [exportingCharacterId, importingCharacter],
  );

  const leave = useCallback(
    async (destination: "chat" | "settings"): Promise<void> => {
      if (selectedCharacter === undefined) return;
      try {
        await setActiveCharacter(selectedCharacter.id);
        if (destination === "chat") onClose();
        else onOpenSettings();
      } catch (leaveError) {
        notify({
          channel: "toast",
          level: "error",
          message:
            leaveError instanceof Error
              ? leaveError.message
              : "切换角色失败，请重试。",
          dedupeKey: "character-leave",
        });
      }
    },
    [
      onClose,
      onOpenSettings,
      selectedCharacter,
      setActiveCharacter,
    ],
  );

  return {
    availableModelIds,
    packages,
    bindPackage,
    installPackage,
    removePackage,
    busyAssetMutation,
    cancelImportCharacter,
    characters,
    clearCharacterPortrait,
    clearCharacterThumbnail,
    confirmCharacterDelete,
    createCharacter,
    creating,
    deleteCandidate,
    error,
    exportCharacter,
    exportingCharacterId,
    focusNameId,
    importCharacter,
    importTask,
    importingCharacter,
    importSteps,
    importOutcome,
    importCancelling,
    dismissImport,
    leave,
    models,
    providers,
    replaceCharacterPortrait,
    replaceCharacterThumbnail,
    requestCharacterDelete,
    selectedCharacter,
    selectCharacter,
    updateCharacter,
    clearDeleteCandidate: (): void => setDeleteCandidate(null),
    clearFocusName: (): void => setFocusNameId(null),
  };
}

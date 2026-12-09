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
import type {
  ActionImportFileKind,
  AvatarAction,
  AvatarModel,
  CharacterActionRole,
  CharacterAssetState,
  ImportSingleActionRequest,
  PickActionImportFileResult,
  UpdateAvatarActionRequest,
} from "../../../shared/characterAssets";
import type { PackageProgress } from "../../../shared/characterPackages";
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
  const [avatarModels, setAvatarModels] = useState<readonly AvatarModel[]>([]);
  const [avatarActions, setAvatarActions] = useState<readonly AvatarAction[]>([]);
  const [characterAssetState, setCharacterAssetState] =
    useState<CharacterAssetState | null>(null);
  const [importTask, setImportTask] = useState<"character" | "model" | "actionPack" | null>(null);
  const [importSteps, setImportSteps] = useState<PackageProgress[]>([]);
  const [importOutcome, setImportOutcome] = useState<
    { kind: "failed"; message: string } | { kind: "cancelled" } | null
  >(null);
  const [importCancelling, setImportCancelling] = useState(false);
  const hasImportProgressRef = useRef(false);
  const [exportingCharacterId, setExportingCharacterId] = useState<string | null>(null);
  const [busyAssetMutation, setBusyAssetMutation] = useState(false);
  const importingCharacter = importTask !== null;
  const importRequestIdRef = useRef<string | null>(null);
  const mountedRef = useRef(true);
  const [selectedId, setSelectedId] = useState<string>(
    activeCharacter.id,
  );
  const [focusNameId, setFocusNameId] = useState<string | null>(null);
  const [deleteCandidate, setDeleteCandidate] =
    useState<CharacterDeleteCandidate | null>(null);
  const [error, setError] = useState<string | null>(null);

  const refreshLibraries = useCallback(async (): Promise<void> => {
    const [loadedModels, loadedActions] = await Promise.all([
      window.katarune.listAvatarModels(),
      window.katarune.listAvatarActions(),
    ]);
    if (!mountedRef.current) return;
    setAvatarModels(loadedModels);
    setAvatarActions(loadedActions);
  }, []);

  useEffect(() => {
    mountedRef.current = true;
    let active = true;
    void Promise.all([
      window.katarune.listCharacters(),
      window.katarune.listModelConfigs(),
      window.katarune.listProviderConfigs(),
      window.katarune.listAvailableModels(),
      window.katarune.listAvatarModels(),
      window.katarune.listAvatarActions(),
    ])
      .then(
        ([
          characterResult,
          modelResult,
          providerResult,
          speechModels,
          loadedAvatarModels,
          loadedAvatarActions,
        ]) => {
          if (!active) return;
          setCharacters(characterResult.characters);
          setModels(modelResult.modelConfigs);
          setProviders(providerResult.providerConfigs);
          setAvailableModelIds(
            new Set(speechModels.modelConfigIds),
          );
          setAvatarModels(loadedAvatarModels);
          setAvatarActions(loadedAvatarActions);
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
    const unsubscribeProgress = window.katarune.onCharacterAssetProgress((progress) => {
      if (active && progress.requestId === importRequestIdRef.current) {
        hasImportProgressRef.current = true;
        setImportSteps((steps) => steps.at(-1)?.phase === progress.phase
          ? [...steps.slice(0, -1), progress]
          : [...steps, progress]);
      }
    });
    return () => {
      active = false;
      mountedRef.current = false;
      unsubscribeProgress();
      if (importRequestIdRef.current !== null) {
        void window.katarune.cancelCharacterPackageFileImport({
          requestId: importRequestIdRef.current,
        });
      }
    };
  }, [activeCharacter.id]);

  const selectedCharacter =
    characters.find((character) => character.id === selectedId) ??
    characters[0];

  const selectedCharacterId = selectedCharacter?.id;
  useEffect(() => {
    if (!selectedCharacterId) {
      setCharacterAssetState(null);
      return;
    }
    let active = true;
    void window.katarune
      .getCharacterAssetState({ characterId: selectedCharacterId })
      .then((state) => {
        if (active) setCharacterAssetState(state);
      })
      .catch((loadError: unknown) => {
        if (active) {
          notify({
            channel: "toast",
            level: "error",
            message:
              loadError instanceof Error
                ? loadError.message
                : "无法读取角色形象与动作状态。",
            dedupeKey: `character-asset-state:${selectedCharacterId}`,
          });
        }
      });
    return () => {
      active = false;
    };
  }, [selectedCharacterId]);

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
      void refreshLibraries();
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
  }, [creating, refreshLibraries]);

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
      void refreshLibraries();
      notify({
        level: "success",
        message: "角色已删除。",
        dedupeKey: `character-deleted:${deletedId}`,
      });
    }, [
      deleteCandidate,
      deleteCharacterSession,
      refreshLibraries,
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

  const setCharacterModel = useCallback(
    (characterId: string, modelId: string): Promise<void> =>
      runAssetMutation(`character-model:${characterId}`, "切换模型失败，请重试。", async () => {
        const updated = await window.katarune.setCharacterModel({ characterId, modelId });
        await applyUpdatedCharacter(updated);
        const [, state] = await Promise.all([
          refreshLibraries(),
          window.katarune.getCharacterAssetState({ characterId }),
        ]);
        if (mountedRef.current) setCharacterAssetState(state);
      }),
    [applyUpdatedCharacter, refreshLibraries, runAssetMutation],
  );

  const deleteAvatarModel = useCallback(
    (id: string): Promise<void> =>
      runAssetMutation(`delete-model:${id}`, "删除模型失败，请重试。", async () => {
        await window.katarune.deleteAvatarModel({ id });
        await refreshLibraries();
        notify({
          channel: "toast",
          level: "success",
          message: "模型已删除。",
          dedupeKey: `deleted-model:${id}`,
        });
      }),
    [refreshLibraries, runAssetMutation],
  );

  const replaceCharacterPortrait = useCallback(
    (characterId: string): Promise<void> =>
      runAssetMutation(`replace-portrait:${characterId}`, "更换立绘失败，请重试。", async () => {
        const result = await window.katarune.replaceCharacterPortrait({ characterId });
        if (result.canceled || !result.character) return;
        await applyUpdatedCharacter(result.character);
        const state = await window.katarune.getCharacterAssetState({ characterId });
        if (mountedRef.current) setCharacterAssetState(state);
      }),
    [applyUpdatedCharacter, runAssetMutation],
  );

  const clearCharacterPortrait = useCallback(
    (characterId: string): Promise<void> =>
      runAssetMutation(`clear-portrait:${characterId}`, "重置立绘失败，请重试。", async () => {
        const updated = await window.katarune.clearCharacterPortrait({ characterId });
        await applyUpdatedCharacter(updated);
        const state = await window.katarune.getCharacterAssetState({ characterId });
        if (mountedRef.current) setCharacterAssetState(state);
      }),
    [applyUpdatedCharacter, runAssetMutation],
  );

  const replaceCharacterThumbnail = useCallback(
    (characterId: string): Promise<void> =>
      runAssetMutation(`replace-thumbnail:${characterId}`, "更换头像失败，请重试。", async () => {
        const result = await window.katarune.replaceCharacterThumbnail({ characterId });
        if (result.canceled || !result.character) return;
        await applyUpdatedCharacter(result.character);
        const state = await window.katarune.getCharacterAssetState({ characterId });
        if (mountedRef.current) setCharacterAssetState(state);
      }),
    [applyUpdatedCharacter, runAssetMutation],
  );

  const clearCharacterThumbnail = useCallback(
    (characterId: string): Promise<void> =>
      runAssetMutation(`clear-thumbnail:${characterId}`, "重置头像失败，请重试。", async () => {
        const updated = await window.katarune.clearCharacterThumbnail({ characterId });
        await applyUpdatedCharacter(updated);
        const state = await window.katarune.getCharacterAssetState({ characterId });
        if (mountedRef.current) setCharacterAssetState(state);
      }),
    [applyUpdatedCharacter, runAssetMutation],
  );

  const setCharacterActionMount = useCallback(
    (
      characterId: string,
      actionId: string,
      mounted: boolean,
      role?: CharacterActionRole,
    ): Promise<void> =>
      runAssetMutation(`mount-action:${characterId}:${actionId}`, "更新动作挂载失败，请重试。", async () => {
        const state = await window.katarune.setCharacterActionMount({
          characterId,
          actionId,
          mounted,
          ...(role !== undefined ? { role } : {}),
        });
        if (mountedRef.current) setCharacterAssetState(state);
        await refreshLibraries();
      }),
    [refreshLibraries, runAssetMutation],
  );

  const setCharacterIdleBase = useCallback(
    (characterId: string, actionId: string | null): Promise<void> =>
      runAssetMutation(`idle-base:${characterId}`, "设置待机动作失败，请重试。", async () => {
        const state = await window.katarune.setCharacterIdleBase({
          characterId,
          actionId,
        });
        if (mountedRef.current) {
          setCharacterAssetState(state);
          setCharacters((current) =>
            current.map((character) =>
              character.id === characterId
                ? { ...character, idleBaseActionId: state.idleBaseActionId }
                : character,
            ),
          );
        }
        await refreshLibraries();
      }),
    [refreshLibraries, runAssetMutation],
  );

  const updateAvatarAction = useCallback(
    async (request: UpdateAvatarActionRequest): Promise<AvatarAction> => {
      const updated = await window.katarune.updateAvatarAction(request);
      if (mountedRef.current) {
        setAvatarActions((current) =>
          current.map((action) => (action.id === updated.id ? updated : action)),
        );
      }
      notify({
        channel: "toast",
        level: "success",
        message: "动作信息已更新。",
        dedupeKey: `update-action:${updated.id}`,
      });
      return updated;
    },
    [],
  );

  const deleteAvatarAction = useCallback(
    (id: string): Promise<void> =>
      runAssetMutation(`delete-action:${id}`, "删除动作失败，请重试。", async () => {
        await window.katarune.deleteAvatarAction({ id });
        await refreshLibraries();
        notify({
          channel: "toast",
          level: "success",
          message: "动作已删除。",
          dedupeKey: `deleted-action:${id}`,
        });
      }),
    [refreshLibraries, runAssetMutation],
  );

  const dismissImport = useCallback(() => {
    setImportTask(null);
    setImportSteps([]);
    setImportOutcome(null);
    setImportCancelling(false);
  }, []);

  const finishImport = useCallback((outcome: typeof importOutcome) => {
    importRequestIdRef.current = null;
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
    importRequestIdRef.current = requestId;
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
      setCharacters((current) => [...current, created]);
      setSelectedId(created.id);
      await refreshLibraries();
      const state = await window.katarune.getCharacterAssetState({
        characterId: created.id,
      });
      if (mountedRef.current) setCharacterAssetState(state);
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
  }, [busyAssetMutation, finishImport, importTask, refreshLibraries]);

  const importAvatarModel = useCallback(
    async (characterId: string): Promise<void> => {
      if (importTask !== null || busyAssetMutation) return;
      const requestId = crypto.randomUUID();
      importRequestIdRef.current = requestId;
      setImportTask("model");
      hasImportProgressRef.current = false;
      let outcome: typeof importOutcome = null;
      try {
        const result = await window.katarune.importAvatarModel({
          requestId,
          characterId,
        });
        if (!mountedRef.current) return;
        if (result.canceled || !result.model) {
          outcome = { kind: "cancelled" };
          return;
        }
        const [characterResult, state] = await Promise.all([
          window.katarune.listCharacters(),
          window.katarune.getCharacterAssetState({ characterId }),
          refreshLibraries(),
        ]);
        if (!mountedRef.current) return;
        setCharacters(characterResult.characters);
        setCharacterAssetState(state);
        notify({
          channel: "toast",
          level: "success",
          message: `已导入模型「${result.model.name}」并切换使用。`,
          dedupeKey: `model-import:${result.model.id}`,
        });
      } catch (importError) {
        outcome = { kind: "failed", message: ipcErrorMessage(importError, "导入模型失败，请重试。") };
      } finally {
        finishImport(outcome);
      }
    },
    [busyAssetMutation, finishImport, importTask, refreshLibraries],
  );

  const importActionPack = useCallback(
    async (characterId: string): Promise<void> => {
      if (importTask !== null || busyAssetMutation) return;
      const requestId = crypto.randomUUID();
      importRequestIdRef.current = requestId;
      setImportTask("actionPack");
      hasImportProgressRef.current = false;
      let outcome: typeof importOutcome = null;
      try {
        const result = await window.katarune.importAvatarActionPack({
          requestId,
          characterId,
        });
        if (!mountedRef.current) return;
        if (result.canceled) {
          outcome = { kind: "cancelled" };
          return;
        }
        const [state] = await Promise.all([
          window.katarune.getCharacterAssetState({ characterId }),
          refreshLibraries(),
        ]);
        if (!mountedRef.current) return;
        setCharacterAssetState(state);
        notify({
          channel: "toast",
          level: "success",
          message: `已导入 ${result.actions.length} 个动作并挂载到当前角色。`,
          dedupeKey: `action-pack-import:${characterId}`,
        });
      } catch (importError) {
        outcome = { kind: "failed", message: ipcErrorMessage(importError, "导入动作包失败，请重试。") };
      } finally {
        finishImport(outcome);
      }
    },
    [busyAssetMutation, finishImport, importTask, refreshLibraries],
  );

  const pickActionImportFile = useCallback(
    (kind: ActionImportFileKind): Promise<PickActionImportFileResult> =>
      window.katarune.pickActionImportFile({ kind }),
    [],
  );

  const importSingleAction = useCallback(
    async (request: ImportSingleActionRequest): Promise<AvatarAction> => {
      const result = await window.katarune.importSingleAvatarAction(request);
      if (mountedRef.current) {
        const [state] = await Promise.all([
          window.katarune.getCharacterAssetState({
            characterId: request.characterId,
          }),
          refreshLibraries(),
        ]);
        if (mountedRef.current) setCharacterAssetState(state);
      }
      notify({
        channel: "toast",
        level: "success",
        message: `已添加动作「${result.action.name}」。`,
        dedupeKey: `single-action-import:${result.action.id}`,
      });
      return result.action;
    },
    [refreshLibraries],
  );

  const cancelImportCharacter = useCallback((): void => {
    const requestId = importRequestIdRef.current;
    if (requestId === null || importCancelling) return;
    setImportCancelling(true);
    void window.katarune.cancelCharacterPackageFileImport({ requestId }).catch(() => {
      if (importRequestIdRef.current !== requestId) return;
      setImportCancelling(false);
      notify({ channel: "toast", level: "error", message: "无法取消导入，请重试。" });
    });
  }, [importCancelling]);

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
    avatarActions,
    avatarModels,
    busyAssetMutation,
    cancelImportCharacter,
    characterAssetState,
    characters,
    clearCharacterPortrait,
    clearCharacterThumbnail,
    confirmCharacterDelete,
    createCharacter,
    creating,
    deleteAvatarAction,
    deleteAvatarModel,
    deleteCandidate,
    error,
    exportCharacter,
    exportingCharacterId,
    focusNameId,
    importActionPack,
    importAvatarModel,
    importCharacter,
    importSingleAction,
    importTask,
    importingCharacter,
    importSteps,
    importOutcome,
    importCancelling,
    dismissImport,
    leave,
    models,
    pickActionImportFile,
    providers,
    replaceCharacterPortrait,
    replaceCharacterThumbnail,
    requestCharacterDelete,
    selectedCharacter,
    selectCharacter,
    setCharacterActionMount,
    setCharacterIdleBase,
    setCharacterModel,
    updateAvatarAction,
    updateCharacter,
    clearDeleteCandidate: (): void => setDeleteCandidate(null),
    clearFocusName: (): void => setFocusNameId(null),
  };
}

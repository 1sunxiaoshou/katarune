import { selectionCopy } from "@/components/model-selection-copy";
import {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
  type FocusEvent,
} from "react";
import {
  BoxIcon,
  PersonStandingIcon,
  SparklesIcon,
  UserRoundIcon,
} from "lucide-react";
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
import { CharacterAppearancePanel } from "./CharacterAppearancePanel";
import { CharacterActionsPanel } from "./CharacterActionsPanel";
import { ProviderLogo } from "@/components/provider-logo";
import { Textarea } from "@/components/ui/textarea";
import {
  Tabs,
  TabsContent,
  TabsIndicator,
  TabsList,
  TabsTrigger,
} from "@/components/ui/tabs";
import {
  ModelSelectorSetupButton,
  ModelSelectorContent,
  ModelSelectorEmpty,
  ModelSelectorGroup,
  ModelSelectorItem,
  ModelSelectorList,
  ModelSelectorRoot,
  ModelSelectorSearch,
  ModelSelectorTrigger,
  type ModelOption,
} from "@/components/model-selector";
import {
  parseSpeechModelMetadata,
  type Character,
  type ModelConfig,
  type ProviderConfig,
  type UpdateCharacterRequest,
} from "../../../shared/ipc";
import { useApplicationSettings } from "../settings/ApplicationSettingsProvider";
import { defaultVoiceForModel } from "../../../shared/speechSelection";
import { SpeechVoicePicker } from "../speech/SpeechVoicePicker";
import { notify } from "../notifications";

const NO_MODEL_ID = "__katarune_no_model__";
const DEFAULT_SPEECH_ID = "__default_speech__";
export const NEW_CHARACTER_NAME = "未命名角色";

export interface CharacterDeleteCandidate {
  readonly character: Character;
  readonly threadCount: number;
}

type SaveState =
  | { readonly status: "idle"; readonly message: string }
  | { readonly status: "dirty"; readonly message: string }
  | { readonly status: "saving"; readonly message: string }
  | { readonly status: "saved"; readonly message: string }
  | { readonly status: "error"; readonly message: string };

export type CharacterSectionTab = "basic" | "persona" | "appearance" | "actions";

const CHARACTER_TABS: readonly {
  readonly id: CharacterSectionTab;
  readonly label: string;
  readonly Icon: typeof UserRoundIcon;
}[] = [
  { id: "basic", label: "基础", Icon: UserRoundIcon },
  { id: "persona", label: "人格", Icon: SparklesIcon },
  { id: "appearance", label: "形象", Icon: BoxIcon },
  { id: "actions", label: "动作", Icon: PersonStandingIcon },
];

interface CharacterEditorProps {
  readonly activeTab: CharacterSectionTab;
  readonly availableModelIds: ReadonlySet<string>;
  readonly avatarActions: readonly AvatarAction[];
  readonly avatarModels: readonly AvatarModel[];
  readonly busyAssetMutation: boolean;
  readonly character: Character;
  readonly characterAssetState: CharacterAssetState | null;
  readonly focusName: boolean;
  readonly models: readonly ModelConfig[];
  readonly onClearPortrait: () => void;
  readonly onClearThumbnail: () => void;
  readonly onDeleteAction: (actionId: string) => void;
  readonly onDeleteModel: (modelId: string) => void;
  readonly onFocusNameHandled: () => void;
  readonly onImportActionPack: () => void;
  readonly onImportModel: () => void;
  readonly onImportSingleAction: (
    request: ImportSingleActionRequest,
  ) => Promise<AvatarAction>;
  readonly onPickActionFile: (
    kind: ActionImportFileKind,
  ) => Promise<PickActionImportFileResult>;
  readonly onReplacePortrait: () => void;
  readonly onReplaceThumbnail: () => void;
  readonly onSelectModel: (modelId: string) => void;
  readonly onSetIdleBase: (actionId: string | null) => void;
  readonly onTabChange: (tab: CharacterSectionTab) => void;
  readonly onToggleActionMount: (
    actionId: string,
    mounted: boolean,
    role?: CharacterActionRole,
  ) => void;
  readonly onUpdateAction: (
    request: UpdateAvatarActionRequest,
  ) => Promise<AvatarAction>;
  readonly providers: readonly ProviderConfig[];
  readonly onCharacterUpdated: (
    request: UpdateCharacterRequest,
  ) => Promise<Character>;
  readonly onOpenSettings: () => void;
}

export function CharacterEditor({
  activeTab,
  availableModelIds,
  avatarActions,
  avatarModels,
  busyAssetMutation,
  character,
  characterAssetState,
  focusName,
  models,
  onClearPortrait,
  onClearThumbnail,
  onDeleteAction,
  onDeleteModel,
  onFocusNameHandled,
  onImportActionPack,
  onImportModel,
  onImportSingleAction,
  onPickActionFile,
  onReplacePortrait,
  onReplaceThumbnail,
  onSelectModel,
  onSetIdleBase,
  onTabChange,
  onToggleActionMount,
  onUpdateAction,
  providers,
  onCharacterUpdated,
  onOpenSettings,
}: CharacterEditorProps): React.JSX.Element {
  const { appSettings } = useApplicationSettings();
  const nameInput = useRef<HTMLInputElement>(null);
  const activeCharacterIdRef = useRef(character.id);
  activeCharacterIdRef.current = character.id;
  const [trackedCharacterId, setTrackedCharacterId] = useState(character.id);
  const [name, setName] = useState(character.name);
  const [systemPrompt, setSystemPrompt] = useState(character.systemPrompt);
  const [selectedSpeechModelId, setSelectedSpeechModelId] = useState<string | null>(
    character.useDefaultSpeechModel ? DEFAULT_SPEECH_ID : character.speechModelConfigId,
  );
  const [saveState, setSaveState] = useState<SaveState>({
    status: "idle",
    message: "",
  });
  if (trackedCharacterId !== character.id) {
    setTrackedCharacterId(character.id);
    setName(character.name);
    setSystemPrompt(character.systemPrompt);
    setSelectedSpeechModelId(
      character.useDefaultSpeechModel ? DEFAULT_SPEECH_ID : character.speechModelConfigId,
    );
    setSaveState({
      status: "idle",
      message: "",
    });
  }
  useEffect(() => {
    setSelectedSpeechModelId(character.useDefaultSpeechModel ? DEFAULT_SPEECH_ID : character.speechModelConfigId);
  }, [character.id, character.useDefaultSpeechModel, character.speechModelConfigId]);
  useEffect(() => {
    if (!focusName) return;
    if (activeTab !== "basic") {
      onTabChange("basic");
      return;
    }
    const frame = requestAnimationFrame(() => {
      nameInput.current?.focus();
      nameInput.current?.select();
      onFocusNameHandled();
    });
    return () => cancelAnimationFrame(frame);
  }, [activeTab, character.id, focusName, onFocusNameHandled, onTabChange]);
  const availableProviderIds = useMemo(
    () =>
      new Set(
        providers
          .filter((provider) => provider.enabled)
          .map((provider) => provider.id),
      ),
    [providers],
  );
  const availableModels = useMemo(
    () =>
      models.filter(
        (model) =>
          model.enabled &&
          model.modelType === "languageModel" &&
          availableProviderIds.has(model.providerConfigId) &&
          availableModelIds.has(model.id),
      ),
    [availableModelIds, availableProviderIds, models],
  );
  const currentModelAvailable =
    character.modelConfigId === null ||
    availableModels.some((model) => model.id === character.modelConfigId);
  const defaultLanguageModel = availableModels.find((model) => model.id === appSettings.defaultLanguageModelConfigId);
  const defaultLanguageModelOption: ModelOption = {
    id: NO_MODEL_ID,
    name: appSettings.defaultLanguageModelConfigId === null ? selectionCopy.modelPlaceholder
      : defaultLanguageModel?.displayName ?? defaultLanguageModel?.modelId
        ?? selectionCopy.unavailable,
    badge: "默认",
    placeholder: appSettings.defaultLanguageModelConfigId === null,
  };
  const availableSpeechModels = useMemo(
    () =>
      models.filter(
        (model) =>
          model.modelType === "speechModel" &&
          availableModelIds.has(model.id),
      ),
    [availableModelIds, models],
  );
  const currentSpeechModelAvailable =
    character.speechModelConfigId === null ||
    availableSpeechModels.some(
      (model) => model.id === character.speechModelConfigId,
    );

  const pendingSaves = useRef(new Set<Promise<unknown>>());
  const saveFailed = useRef(false);
  const openingSettings = useRef(false);
  const openModelSettings = async (): Promise<void> => {
    if (openingSettings.current) return;
    openingSettings.current = true;
    try {
      await Promise.allSettled([...pendingSaves.current]);
      if (!saveFailed.current) onOpenSettings();
    } finally { openingSettings.current = false; }
  };

  const persist = useCallback(
    async (request: UpdateCharacterRequest): Promise<void> => {
      setSaveState({ status: "saving", message: "保存中…" });
      const saving = onCharacterUpdated(request);
      pendingSaves.current.add(saving);
      try {
        await saving;
        saveFailed.current = false;
        if (activeCharacterIdRef.current === request.id) {
          setSaveState({ status: "saved", message: "" });
        }
      } catch (error) {
        saveFailed.current = true;
        notify({ level: "error", message: error instanceof Error ? error.message : "保存失败，请重试。", dedupeKey: `character-save:${request.id}` });
        if (activeCharacterIdRef.current === request.id) {
          setSaveState({
            status: "error",
            message:
              error instanceof Error ? error.message : "保存失败，请重试。",
          });
        }
      } finally {
        pendingSaves.current.delete(saving);
      }
    },
    [onCharacterUpdated],
  );

  const saveName = (event: FocusEvent<HTMLInputElement>): void => {
    const normalized = event.currentTarget.value.trim();
    if (normalized.length === 0) {
      setName(character.name);
      setSaveState({ status: "error", message: "角色名称不能为空。" });
      notify({ level: "error", message: "角色名称不能为空，已恢复原名称。", dedupeKey: `character-name:${character.id}` });
      return;
    }
    if (normalized === character.name) {
      setName(normalized);
      return;
    }
    setName(normalized);
    void persist({ id: character.id, name: normalized });
  };

  const saveSystemPrompt = (): void => {
    if (systemPrompt === character.systemPrompt) return;
    void persist({ id: character.id, systemPrompt });
  };

  const groupedModels = useMemo(
    () =>
      providers
        .filter((provider) => availableProviderIds.has(provider.id))
        .map((provider) => ({
          provider,
          options: availableModels
            .filter((model) => model.providerConfigId === provider.id)
            .map(
              (model): ModelOption => ({
                id: model.id,
                name: model.displayName ?? model.modelId,
                description: model.modelId,
                icon: (
                  <ProviderLogo
                    className="size-3.5"
                    providerType={provider.providerType}
                  />
                ),
                keywords: [
                  provider.displayName,
                  provider.providerType,
                  model.modelId,
                ],
              }),
            ),
        }))
        .filter((group) => group.options.length > 0),
    [availableModels, availableProviderIds, providers],
  );
  const unavailableModelOption = useMemo<ModelOption | null>(
    () =>
      !currentModelAvailable && character.modelConfigId !== null
        ? {
            id: character.modelConfigId,
            name: selectionCopy.unavailable,
            description: "该模型已被删除、禁用，或所属供应商不可用",
            disabled: true,
          }
        : null,
    [character.modelConfigId, currentModelAvailable],
  );
  const modelOptions = useMemo(
    () => [
      defaultLanguageModelOption,
      ...(unavailableModelOption === null ? [] : [unavailableModelOption]),
      ...groupedModels.flatMap((group) => group.options),
    ],
    [defaultLanguageModelOption, groupedModels, unavailableModelOption],
  );
  const groupedSpeechModels = useMemo(
    () =>
      providers
        .filter((provider) =>
          availableSpeechModels.some(
            (model) => model.providerConfigId === provider.id,
          ),
        )
        .map((provider) => ({
          provider,
          options: availableSpeechModels
            .filter((model) => model.providerConfigId === provider.id)
            .map(
              (model): ModelOption => ({
                id: model.id,
                name: model.displayName ?? model.modelId,
                description: model.modelId,
                icon: (
                  <ProviderLogo
                    className="size-3.5"
                    providerType={provider.providerType}
                  />
                ),
                keywords: [
                  provider.displayName,
                  provider.providerType,
                  model.modelId,
                ],
              }),
            ),
        }))
        .filter((group) => group.options.length > 0),
    [availableSpeechModels, providers],
  );
  const unavailableSpeechModelOption = useMemo<ModelOption | null>(
    () =>
      !currentSpeechModelAvailable && character.speechModelConfigId !== null
        ? {
            id: character.speechModelConfigId,
            name: selectionCopy.unavailable,
            description:
              "该模型已被删除、禁用、改变类别，或所属供应商不可用",
            disabled: true,
          }
        : null,
    [character.speechModelConfigId, currentSpeechModelAvailable],
  );
  const defaultSpeechModel = availableSpeechModels.find((model) => model.id === appSettings.defaultSpeechModelConfigId);
  const defaultSpeechModelOption: ModelOption = {
    id: DEFAULT_SPEECH_ID,
    name: appSettings.defaultSpeechModelConfigId === null ? selectionCopy.modelPlaceholder
      : defaultSpeechModel?.displayName ?? defaultSpeechModel?.modelId
        ?? selectionCopy.unavailable,
    badge: "默认",
    placeholder: appSettings.defaultSpeechModelConfigId === null,
  };
  const speechModelOptions = [defaultSpeechModelOption,
    ...(unavailableSpeechModelOption ? [unavailableSpeechModelOption] : []),
    ...groupedSpeechModels.flatMap((group) => group.options)];
  const effectiveSpeechModelId = selectedSpeechModelId === DEFAULT_SPEECH_ID
    ? appSettings.defaultSpeechModelConfigId : selectedSpeechModelId;
  const selectedSpeechModel = models.find((model) => model.id === effectiveSpeechModelId);
  const defaultVoice = defaultVoiceForModel(selectedSpeechModel, appSettings);
  const voiceName = (id: string | null) => selectedSpeechModel
    ? parseSpeechModelMetadata(selectedSpeechModel.metadata)?.voices?.find((voice) => voice.id === id)?.displayName ?? id
    : id;
  const voiceNeedsConfirmation = !character.useDefaultSpeechVoice && character.speechVoice !== null
    && character.speechModelConfigId !== effectiveSpeechModelId;

  const handleTabChange = (next: string | null): void => {
    if (
      next === "basic" ||
      next === "persona" ||
      next === "appearance" ||
      next === "actions"
    ) {
      onTabChange(next);
    }
  };

  return (
    <Tabs
      className="contents"
      orientation="vertical"
      value={activeTab}
      onValueChange={handleTabChange}
    >
      <aside className="character-nav-panel min-h-0" aria-label="角色配置分类">
        <TabsList className="character-nav-list relative isolate flex-col! items-stretch gap-4 bg-transparent p-0">
          <TabsIndicator className="settings-tabs-indicator" />
          {CHARACTER_TABS.map(({ id, label, Icon }) => (
            <TabsTrigger
              key={id}
              className="z-[1] min-h-11 w-full! justify-start px-3 data-active:bg-transparent! data-active:text-primary-foreground data-active:shadow-none! data-active:hover:text-primary-foreground dark:data-active:bg-transparent! dark:data-active:text-primary-foreground dark:data-active:hover:text-primary-foreground"
              data-testid={`character-tab-${id}`}
              value={id}
            >
              <Icon aria-hidden="true" />
              {label}
            </TabsTrigger>
          ))}
        </TabsList>
      </aside>

      <section className="character-detail-panel" aria-label="角色资料">
        <TabsContent
          className="character-panel-content character-basic-panel"
          value="basic"
          keepMounted
        >
          <div className="character-name-pill-wrap">
            <label className="sr-only" htmlFor="character-name">角色名称</label>
            <input
              ref={nameInput}
              className="character-name-pill"
              id="character-name"
              data-testid="character-name"
              maxLength={50}
              value={name}
              onBlur={saveName}
              onKeyDown={(event) => {
                if (event.key === "Enter") event.currentTarget.blur();
              }}
              onChange={(event) => {
                setName(event.target.value);
                setSaveState({ status: "dirty", message: "" });
              }}
            />
          </div>

          <div className="character-field">
            <label htmlFor="character-model">心智</label>
            {availableModels.length === 0 ? (
              <ModelSelectorSetupButton
                id="character-model"
                className="character-pill-trigger"
                data-testid="character-model"
                aria-label="对话模型：前往模型设置"
                warning={!currentModelAvailable}
                onClick={openModelSettings}
              />
            ) : (
              <ModelSelectorRoot
                models={modelOptions}
                value={character.modelConfigId ?? NO_MODEL_ID}
                onValueChange={(value) => {
                  void persist({
                    id: character.id,
                    modelConfigId: value === NO_MODEL_ID ? null : value,
                  });
                }}
              >
                <ModelSelectorTrigger
                  id="character-model"
                  variant="muted"
                  className="character-pill-trigger w-full"
                  onSetup={character.modelConfigId === null && appSettings.defaultLanguageModelConfigId === null ? openModelSettings : undefined}
                  data-model-id={character.modelConfigId ?? ""}
                  data-testid="character-model"
                />
                <ModelSelectorContent searchable={availableModels.length > 6}>
                  {availableModels.length > 6 && <ModelSelectorSearch placeholder="搜索模型…" />}
                  <ModelSelectorList>
                    <ModelSelectorEmpty />
                    <ModelSelectorGroup>
                      <ModelSelectorItem model={defaultLanguageModelOption} />
                      {unavailableModelOption !== null && (
                        <ModelSelectorItem model={unavailableModelOption} />
                      )}
                    </ModelSelectorGroup>
                    {groupedModels.map(({ provider, options }) => (
                      <ModelSelectorGroup
                        key={provider.id}
                        heading={groupedModels.length > 1 ? provider.displayName : undefined}
                      >
                        {options.map((option) => (
                          <ModelSelectorItem key={option.id} model={option} />
                        ))}
                      </ModelSelectorGroup>
                    ))}
                  </ModelSelectorList>
                </ModelSelectorContent>
              </ModelSelectorRoot>
            )}
          </div>

          <div className="character-field">
            <label htmlFor="character-speech-model">声音</label>
            <div className="grid min-w-0 grid-cols-1 items-start gap-2.5">
              {availableSpeechModels.length === 0 ? (
                <ModelSelectorSetupButton
                  id="character-speech-model"
                  className="character-pill-trigger"
                  data-testid="character-speech-model"
                  aria-label="语音模型：前往模型设置"
                  warning={!currentSpeechModelAvailable}
                  onClick={openModelSettings}
                />
              ) : (
                <ModelSelectorRoot
                  models={speechModelOptions}
                  value={selectedSpeechModelId ?? NO_MODEL_ID}
                  onValueChange={(value) => {
                    const inherits = value === DEFAULT_SPEECH_ID;
                    setSelectedSpeechModelId(value);
                    void persist({
                      id: character.id,
                      useDefaultSpeechModel: inherits,
                      useDefaultSpeechVoice: true,
                      speechModelConfigId: inherits ? null : value,
                      speechVoice: null,
                    });
                  }}
                >
                  <ModelSelectorTrigger
                    id="character-speech-model"
                    variant="muted"
                    className="character-pill-trigger w-full"
                    onSetup={selectedSpeechModelId === DEFAULT_SPEECH_ID && appSettings.defaultSpeechModelConfigId === null ? openModelSettings : undefined}
                    data-model-id={selectedSpeechModelId ?? ""}
                    data-testid="character-speech-model"
                  />
                  <ModelSelectorContent searchable={availableSpeechModels.length > 6}>
                    {availableSpeechModels.length > 6 && <ModelSelectorSearch placeholder="搜索语音模型…" />}
                    <ModelSelectorList>
                      <ModelSelectorEmpty />
                      <ModelSelectorGroup>
                        <ModelSelectorItem model={defaultSpeechModelOption} />
                        {unavailableSpeechModelOption !== null && (
                          <ModelSelectorItem model={unavailableSpeechModelOption} />
                        )}
                      </ModelSelectorGroup>
                      {groupedSpeechModels.map(({ provider, options }) => (
                        <ModelSelectorGroup key={provider.id} heading={groupedSpeechModels.length > 1 ? provider.displayName : undefined}>
                          {options.map((option) => (
                            <ModelSelectorItem key={option.id} model={option} />
                          ))}
                        </ModelSelectorGroup>
                      ))}
                    </ModelSelectorList>
                  </ModelSelectorContent>
                </ModelSelectorRoot>
              )}
              <SpeechVoicePicker
                model={selectedSpeechModel}
                testId="character-speech-voice"
                triggerVariant="muted"
                triggerClassName="character-pill-trigger"
                disabled={!selectedSpeechModel || selectedSpeechModelId === null}
                defaultName={voiceName(defaultVoice)}
                onOpenSettings={openModelSettings}
                value={character.useDefaultSpeechVoice ? null : character.speechVoice}
                onChange={(voice) => void persist({
                  id: character.id,
                  useDefaultSpeechModel: selectedSpeechModelId === DEFAULT_SPEECH_ID,
                  useDefaultSpeechVoice: voice === null,
                  speechModelConfigId: effectiveSpeechModelId,
                  speechVoice: voice,
                })}
              />
            </div>
            {voiceNeedsConfirmation && <p className="text-xs text-destructive">默认模型已变更，请重新选择音色或使用默认音色。</p>}
          </div>

          <p className="character-save-state" data-state={saveState.status} role="status">
            {saveState.status === "saving" ? (
              <>
                <span aria-hidden="true">◇</span>
                {saveState.message}
              </>
            ) : null}
          </p>
        </TabsContent>

        <TabsContent
          className="character-panel-content character-persona-panel"
          value="persona"
          keepMounted
        >
          <div className="character-field character-prompt-field">
            <Textarea
              id="character-system-prompt"
              aria-label="人格"
              className="character-persona-input"
              data-testid="character-system-prompt"
              maxLength={20_000}
              placeholder="写下角色的人格与设定…"
              value={systemPrompt}
              onBlur={saveSystemPrompt}
              onChange={(event) => {
                setSystemPrompt(event.target.value);
                setSaveState({ status: "dirty", message: "" });
              }}
            />
          </div>

          <p className="character-save-state" data-state={saveState.status} role="status">
            {saveState.status === "saving" ? (
              <>
                <span aria-hidden="true">◇</span>
                {saveState.message}
              </>
            ) : null}
          </p>
        </TabsContent>

        <TabsContent
          className="character-panel-content character-panel-content-fill"
          data-testid="character-panel-appearance"
          value="appearance"
        >
          <CharacterAppearancePanel
            character={character}
            assetState={characterAssetState}
            models={avatarModels}
            busy={busyAssetMutation}
            onReplacePortrait={onReplacePortrait}
            onClearPortrait={onClearPortrait}
            onReplaceThumbnail={onReplaceThumbnail}
            onClearThumbnail={onClearThumbnail}
            onSelectModel={onSelectModel}
            onImportModel={onImportModel}
            onDeleteModel={onDeleteModel}
          />
        </TabsContent>

        <TabsContent
          className="character-panel-content character-panel-content-fill"
          data-testid="character-panel-actions"
          value="actions"
        >
          <CharacterActionsPanel
            characterId={character.id}
            actions={avatarActions}
            assetState={characterAssetState}
            busy={busyAssetMutation}
            onToggleMount={onToggleActionMount}
            onSetIdleBase={onSetIdleBase}
            onUpdateAction={onUpdateAction}
            onDeleteAction={onDeleteAction}
            onPickActionFile={onPickActionFile}
            onImportSingleAction={onImportSingleAction}
            onImportActionPack={onImportActionPack}
          />
        </TabsContent>
      </section>
    </Tabs>
  );
}

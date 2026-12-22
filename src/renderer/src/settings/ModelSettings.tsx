import { SpeechVoicePicker } from "../speech/SpeechVoicePicker";
import {
  ArrowUpDownIcon,
  AudioLinesIcon,
  BinaryIcon,
  CheckIcon,
  CircleHelpIcon,
  DownloadIcon,
  FileTextIcon,
  GlobeIcon,
  MicIcon,
  ImageIcon,
  MessageSquareTextIcon,
  PencilIcon,
  PlugZapIcon,
  PlusIcon,
  RefreshCwIcon,
  Trash2Icon,
  VideoIcon,
  Volume2Icon,
  type LucideIcon,
} from "lucide-react";
import { useEffect, useLayoutEffect, useRef, useState, type FormEvent } from "react";
import { Button } from "@/components/ui/button";
import {
  Card,
  CardAction,
  CardContent,
  CardHeader,
  CardTitle,
} from "@/components/ui/card";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Form, FormInput, useFieldError } from "@/components/form";
import { SearchInput } from "@/components/search-input";
import { Label } from "@/components/ui/label";
import { Popover, PopoverContent, PopoverDescription, PopoverTitle, PopoverTrigger } from "@/components/ui/popover";
import { Switch } from "@/components/ui/switch";
import { Tabs, TabsContent } from "@/components/ui/tabs";
import { SettingsSegmentedTabsList } from "./SettingsSegmentedTabsList";
import { providerToolEnabled } from "../../../shared/providers";
import { TooltipIconButton } from "@/components/tooltip-icon-button";
import { ConfirmDialog } from "@/components/confirm-dialog";
import { ProviderLogo } from "@/components/provider-logo";
import { notify } from "../notifications";
import {
  parseSpeechModelSettings,
  speechModelSettingsSchema,
  type DiscoveredModel,
  type DiscoveredModelList,
  type ModelConfig,
  type ModelType,
  type ProviderConfig,
  type ProviderToolDescriptor,
} from "../../../shared/ipc";
import {
  errorMessage,
  type SettingsDataState,
} from "./settingsState";

const MODEL_TYPE_LABELS: Readonly<Record<ModelType, string>> = {
  languageModel: "语言模型",
  embeddingModel: "嵌入模型",
  imageModel: "图像生成模型",
  transcriptionModel: "语音识别模型",
  speechModel: "语音生成模型",
  rerankingModel: "重排序模型",
  videoModel: "视频生成模型",
};

type ModelCategory = "all" | ModelType;

const MODEL_TYPE_CATEGORIES: ReadonlyArray<{
  readonly value: ModelType;
  readonly label: string;
}> = [
  { value: "languageModel", label: "语言" },
  { value: "embeddingModel", label: "嵌入" },
  { value: "imageModel", label: "图像" },
  { value: "transcriptionModel", label: "语音识别" },
  { value: "speechModel", label: "语音生成" },
  { value: "rerankingModel", label: "重排序" },
  { value: "videoModel", label: "视频" },
];

const MODEL_CATEGORIES: ReadonlyArray<{
  readonly value: ModelCategory;
  readonly label: string;
}> = [{ value: "all", label: "全部" }, ...MODEL_TYPE_CATEGORIES];

const MODEL_TYPE_ICONS: Readonly<Record<ModelType, LucideIcon>> = {
  languageModel: MessageSquareTextIcon,
  embeddingModel: BinaryIcon,
  imageModel: ImageIcon,
  transcriptionModel: AudioLinesIcon,
  speechModel: Volume2Icon,
  rerankingModel: ArrowUpDownIcon,
  videoModel: VideoIcon,
};

function findModelCategory(value: string): ModelCategory | undefined {
  return MODEL_CATEGORIES.find((item) => item.value === value)?.value;
}

function findModelType(value: string): ModelType | undefined {
  return MODEL_TYPE_CATEGORIES.find((item) => item.value === value)?.value;
}

function connectionTestTooltip(
  model: ModelConfig,
  callable: boolean,
): string {
  if (!model.enabled) {
    return "模型已关闭";
  }
  if (!callable) {
    return "当前不可调用";
  }
  if (model.modelType === "languageModel") {
    return "测试连接";
  }
  if (model.modelType === "speechModel") {
    const voice = parseSpeechModelSettings(model.settings)?.defaultVoiceId;
    return voice == null
      ? "请先配置默认 Voice ID"
      : "测试连接";
  }
  return "暂不支持连接测试";
}

function matchesSearch(query: string, fields: readonly (string | null | undefined)[]): boolean {
  const tokens = query.normalize("NFKC").toLocaleLowerCase().trim().split(/\s+/).filter(Boolean);
  if (tokens.length === 0) return true;
  const searchableText = fields.filter((field): field is string => field != null).join(" ").normalize("NFKC").toLocaleLowerCase();
  return tokens.every((token) => searchableText.includes(token));
}

function ModelTypeIcon({ type }: { readonly type: ModelType | null }): React.JSX.Element {
  const Icon = type === null ? CircleHelpIcon : MODEL_TYPE_ICONS[type];
  const label = type === null ? "类型未识别" : MODEL_TYPE_LABELS[type];
  return <span className="inline-flex justify-center text-foreground" data-testid="model-type-icon" role="img" aria-label={label} title={label}><Icon className="size-4" aria-hidden="true" /></span>;
}

interface ModelCategoryListProps {
  readonly floating?: boolean | undefined;
  readonly labelledBy?: string | undefined;
  readonly testId?: string | undefined;
  readonly typeOnly?: boolean | undefined;
}

function ModelCategoryList({
  floating = false,
  labelledBy,
  testId = "model-categories",
  typeOnly = false,
}: ModelCategoryListProps): React.JSX.Element {
  const categories = typeOnly ? MODEL_TYPE_CATEGORIES : MODEL_CATEGORIES;
  return (
    <div
      className={`mx-auto w-fit max-w-full shrink-0 overflow-x-auto [scrollbar-width:none] [&::-webkit-scrollbar]:hidden ${
        floating ? "absolute inset-x-0 bottom-0 z-10" : ""
      }`}
      data-testid={testId}
    >
      <SettingsSegmentedTabsList
        aria-labelledby={labelledBy}
        className={typeOnly ? "min-w-[28rem] grid-cols-7" : "min-w-[32rem] grid-cols-8"}
        options={categories}
      />
    </div>
  );
}

type ProviderView = "models" | "tools";
const PROVIDER_VIEWS = [
  { value: "models", label: "模型" },
  { value: "tools", label: "工具" },
] as const satisfies readonly { readonly value: ProviderView; readonly label: string }[];

interface ModelSettingsProps {
  readonly discovery: DiscoveredModelList | null;
  readonly provider: ProviderConfig;
  readonly models: readonly ModelConfig[];
  readonly availableModelIds: ReadonlySet<string>;
  readonly onChanged: (preferredProviderId?: string) => Promise<void>;
  readonly view: ProviderView;
  readonly onViewChange: (view: ProviderView) => void;
}

interface ModelDialogProps {
  readonly provider: ProviderConfig;
  readonly model?: ModelConfig | undefined;
  readonly initialType: ModelType | null;
  readonly initialModelId?: string | undefined;
  readonly initialDisplayName?: string | undefined;
  readonly onOpenChange: (open: boolean) => void;
  readonly onSaved: () => Promise<void>;
}

function ModelDialog({ provider, model, initialType, initialModelId = "", initialDisplayName = "", onOpenChange, onSaved }: ModelDialogProps): React.JSX.Element {
  const editing = model !== undefined;
  const [modelType, setModelType] = useState<ModelType | null>(model?.modelType ?? initialType);
  const [modelId, setModelId] = useState(model?.modelId ?? initialModelId);
  const [displayName, setDisplayName] = useState(model?.displayName ?? initialDisplayName);
  const [defaultVoiceId, setDefaultVoiceId] = useState(
    model?.modelType === "speechModel"
      ? parseSpeechModelSettings(model.settings)?.defaultVoiceId ?? ""
      : "",
  );
  const [submitting, setSubmitting] = useState(false);
  const typeAnchor = useRef<HTMLDivElement>(null);
  const [typeError, setTypeError] = useState(false);
  useFieldError(typeAnchor, typeError ? "请选择模型类别。" : null);

  const submit = async (event: FormEvent<HTMLFormElement>): Promise<void> => {
    event.preventDefault();
    if (modelType === null) {
      setTypeError(true);
      typeAnchor.current?.querySelector<HTMLElement>('[role="tab"]')?.focus();
      return;
    }
    setSubmitting(true);
    try {
      if (editing) {
        await window.katarune.updateModelConfig({
          id: model.id,
          modelType,
          modelId: modelId.trim(),
          displayName: displayName.trim().length === 0 ? null : displayName.trim(),
          settings:
            modelType === "speechModel"
              ? speechModelSettingsSchema.parse({
                  defaultVoiceId:
                    defaultVoiceId.trim().length === 0
                      ? null
                      : defaultVoiceId.trim(),
                })
              : modelType === "languageModel" &&
                  model.modelType === "languageModel"
                ? model.settings
                : null,
          enabled: model.enabled,
        });
      } else {
        await window.katarune.createModelConfig({
          providerConfigId: provider.id,
          modelType,
          modelId: modelId.trim(),
          displayName: displayName.trim().length === 0 ? null : displayName.trim(),
          settings:
            modelType === "speechModel"
              ? speechModelSettingsSchema.parse({
                  defaultVoiceId:
                    defaultVoiceId.trim().length === 0
                      ? null
                      : defaultVoiceId.trim(),
                })
              : null,
          enabled: true,
        });
      }
      await onSaved();
      notify({
        level: "success",
        message: "模型配置已保存。",
        dedupeKey: `model-saved:${provider.id}:${modelId.trim()}`,
      });
      onOpenChange(false);
    } catch (error) {
      notify({
        level: "error",
        message: errorMessage(error, editing ? "无法保存模型。" : "无法添加模型。"),
      });
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog open onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-lg">
        <Form className="grid gap-5" onSubmit={(event) => void submit(event)}>
          <DialogHeader>
            <DialogTitle>{editing ? "编辑模型" : "添加模型"}</DialogTitle>
            <DialogDescription className="sr-only">填写模型信息</DialogDescription>
          </DialogHeader>

          <div ref={typeAnchor} className="grid min-w-0 gap-2 rounded-lg field-error-frame" role="group" aria-labelledby="model-type-label" aria-invalid={typeError || undefined} aria-describedby={typeError ? "model-type-error" : undefined}>
            {typeError && <span className="sr-only" id="model-type-error">请选择模型类别。</span>}
            <p className="text-sm leading-none font-medium" id="model-type-label">
              模型类别 <span className="text-destructive" aria-hidden="true">*</span>
            </p>
            <Tabs
              className="min-w-0"
              value={modelType ?? ""}
              onValueChange={(value) => {
                const nextType = findModelType(value);
                if (nextType !== undefined) { setModelType(nextType); setTypeError(false); }
              }}
            >
              <ModelCategoryList
                labelledBy="model-type-label"
                testId="model-type-selector"
                typeOnly
              />
            </Tabs>
          </div>

          <div className="grid gap-2">
            <Label htmlFor="model-id">模型 ID <span className="text-destructive" aria-hidden="true">*</span></Label>
            <FormInput label="模型 ID" id="model-id" required maxLength={500} value={modelId} onChange={(event) => setModelId(event.target.value)} spellCheck={false} />
          </div>

          <div className="grid gap-2">
            <Label htmlFor="model-name">显示名称</Label>
            <FormInput label="显示名称" id="model-name" maxLength={200} value={displayName} onChange={(event) => setDisplayName(event.target.value)} />
          </div>

          {modelType === "speechModel" && (
            <div className="grid gap-2">
              <Label htmlFor="model-default-voice">模型默认 Voice ID</Label>
              <SpeechVoicePicker
                id="model-default-voice"
                testId="model-default-voice"
                model={{ metadata: model?.modelType === "speechModel" ? model.metadata : null }}
                value={defaultVoiceId || null}
                onChange={(value) => setDefaultVoiceId(value ?? "")}
                disabled={submitting}
              />
              <p className="text-xs text-muted-foreground">
                音色目录只提供建议；手动 Voice ID 会原样交给供应商。
              </p>
            </div>
          )}

          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)} disabled={submitting}>取消</Button>
            <Button type="submit" disabled={submitting}>{submitting ? "保存中……" : (editing ? "保存" : "添加")}</Button>
          </DialogFooter>
        </Form>
      </DialogContent>
    </Dialog>
  );
}

type ModelDialogState =
  | { readonly mode: "create"; readonly modelType: ModelType | null; readonly modelId: string; readonly displayName: string }
  | { readonly mode: "edit"; readonly model: ModelConfig };

type QuickAddState = {
  readonly modelId: string;
  readonly status: "saving" | "saved";
};

const PROVIDER_LIST_ROW_CLASS = "grid h-10 min-w-0 grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)_2rem_4rem_7rem] items-center gap-3 rounded-sm px-4";
const PROVIDER_LIST_ID_CLASS = "truncate font-mono text-xs text-foreground";
const PROVIDER_TOOL_ICONS: Record<ProviderToolDescriptor["kind"], LucideIcon> = {
  web: GlobeIcon,
  document: FileTextIcon,
  transcription: MicIcon,
  speech: Volume2Icon,
};

function ProviderTools({ provider, query, saving, onToolChange }: {
  readonly provider: ProviderConfig;
  readonly query: string;
  readonly saving: boolean;
  readonly onToolChange: (tool: ProviderToolDescriptor, enabled: boolean) => void;
}): React.JSX.Element {
  const [tools, setTools] = useState<readonly ProviderToolDescriptor[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const hasCredential = provider.credentialRef !== null;
  const unavailableReason = !provider.enabled ? "供应商未启用" : !hasCredential ? "需要 API Key" : null;

  useEffect(() => {
    let current = true;
    setTools(null);
    setError(null);
    void window.katarune.listProviderTools({ id: provider.id }).then(
      result => { if (current) setTools(result.tools); },
      error => { if (current) setError(errorMessage(error, "无法读取供应商工具。")); },
    );
    return () => { current = false; };
  }, [provider.id, provider.baseUrl]);

  const filtered = tools?.filter(tool => matchesSearch(query, [tool.name, tool.apiPath, tool.id]));
  if (!filtered?.length) {
    return <p className="grid flex-1 place-items-center text-sm text-muted-foreground" role={error ? "alert" : "status"}>
      {error ?? (tools === null ? "加载中…" : tools.length === 0 ? "此供应商暂无可配置的工具" : "没有匹配的工具")}
    </p>;
  }

  return (
    <div className="grid gap-2">
      {filtered.map(tool => {
        const Icon = PROVIDER_TOOL_ICONS[tool.kind];
        const descriptionId = `${tool.id}-description`;
        return (
          <div className={`${PROVIDER_LIST_ROW_CLASS} text-sm text-foreground`} key={tool.id} data-testid="provider-tool-row">
            <span className="truncate font-medium" title={tool.name}>{tool.name}</span>
            <span className={PROVIDER_LIST_ID_CLASS} title={tool.apiPath}>{tool.apiPath}</span>
            <span className="inline-flex justify-center" aria-hidden="true"><Icon className="size-4" /></span>
            <Switch
              size="sm"
              className="justify-self-center"
              aria-label={tool.name}
              aria-describedby={descriptionId}
              checked={providerToolEnabled(provider.settings, tool.settingKey)}
              disabled={saving || unavailableReason !== null}
              onCheckedChange={enabled => onToolChange(tool, enabled)}
            />
            <div className="flex items-center justify-end gap-1">
              <span className="sr-only" id={descriptionId}>{tool.description}</span>
              <span className="min-w-0 truncate text-xs text-muted-foreground" title={unavailableReason ?? undefined}>
                {unavailableReason ?? tool.billing}
              </span>
              <Popover>
                <PopoverTrigger render={<Button type="button" size="icon-sm" variant="ghost" aria-label={`${tool.name}说明`} />}>
                  <CircleHelpIcon aria-hidden="true" />
                </PopoverTrigger>
                <PopoverContent align="end">
                  <PopoverTitle>{tool.name}</PopoverTitle>
                  <PopoverDescription>{tool.description}</PopoverDescription>
                  {!hasCredential && <p className="text-muted-foreground">请先在供应商设置中添加 API Key。</p>}
                </PopoverContent>
              </Popover>
            </div>
          </div>
        );
      })}
    </div>
  );
}

function ModelSettings({ provider, models, availableModelIds, onChanged, discovery, view, onViewChange }: ModelSettingsProps): React.JSX.Element {
  const [modelDialog, setModelDialog] = useState<ModelDialogState | null>(null);
  const [quickAddState, setQuickAddState] = useState<QuickAddState | null>(null);
  const [category, setCategory] = useState<ModelCategory>("all");
  const [searchQuery, setSearchQuery] = useState("");
  const [toolQuery, setToolQuery] = useState("");
  const [savingTool, setSavingTool] = useState(false);
  const [discoveredModels, setDiscoveredModels] = useState<readonly DiscoveredModel[]>([]);
  const [discovering, setDiscovering] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [modelToDelete, setModelToDelete] = useState<ModelConfig | null>(null);
  // Compare saved rows before filtering so searches and tab changes never look like deletions.
  const [renderedModels, setRenderedModels] = useState(models);
  const currentIds = new Set(models.map(model => model.id));
  const removing = renderedModels.some(model => !currentIds.has(model.id));
  useLayoutEffect(() => {
    if (models === renderedModels) return;
    if (!removing || window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
      setRenderedModels(models);
      return;
    }
    const timer = window.setTimeout(() => setRenderedModels(models), 180);
    return () => window.clearTimeout(timer);
  }, [models, renderedModels, removing]);

  const notificationKeyPrefix = `settings.models:${provider.id}`;

  const setToolEnabled = async (tool: ProviderToolDescriptor, enabled: boolean): Promise<void> => {
    setSavingTool(true);
    try {
      await window.katarune.updateProviderConfig({
        id: provider.id,
        displayName: provider.displayName,
        baseUrl: provider.baseUrl,
        settings: { ...provider.settings, [tool.settingKey]: enabled },
        enabled: provider.enabled,
      });
      await onChanged();
    } catch (error) {
      notify({ level: "error", message: errorMessage(error, `无法保存${tool.name}设置。`) });
    } finally {
      setSavingTool(false);
    }
  };

  useEffect(() => {
    setModelDialog(null);
    setCategory("all");
    setSearchQuery("");
    setDiscoveredModels(discovery?.models ?? []);
    setQuickAddState(null);
  }, [provider.id, discovery]);

  const beginCreate = (): void => {
    setModelDialog({ mode: "create", modelType: category === "all" ? null : category, modelId: "", displayName: "" });
  };

  const beginEdit = (model: ModelConfig): void => {
    setModelDialog({ mode: "edit", model });
  };

  const discoverModels = async (): Promise<void> => {
    setDiscovering(true);
    try {
      const result = await window.katarune.discoverProviderModels({ id: provider.id, autoAdd: true });
      setDiscoveredModels(result.models);
      await onChanged(provider.id);
      notify({
        channel: "toast",
        level: result.warning === null ? "success" : "warning",
        message: result.warning ?? `获取到 ${result.models.length} 个模型，已自动添加识别到的模型。`,
        dedupeKey: `${notificationKeyPrefix}:discovery`,
      });
    } catch (error) {
      notify({
        channel: "toast",
        level: "error",
        message: errorMessage(error, "无法获取模型列表。"),
        dedupeKey: `${notificationKeyPrefix}:discovery`,
      });
    } finally {
      setDiscovering(false);
    }
  };

  const addDiscoveredModel = async (model: DiscoveredModel): Promise<void> => {
    if (model.modelType === null) {
      setModelDialog({
        mode: "create",
        modelType: null,
        modelId: model.id,
        displayName: model.displayName ?? "",
      });
      return;
    }

    setQuickAddState({ modelId: model.id, status: "saving" });
    try {
      await window.katarune.createModelConfig({
        providerConfigId: provider.id,
        modelType: model.modelType,
        modelId: model.id,
        displayName: model.displayName,
        settings: null,
        enabled: true,
      });
      setQuickAddState({ modelId: model.id, status: "saved" });
      const successDelay = window.matchMedia("(prefers-reduced-motion: reduce)").matches ? 0 : 420;
      await new Promise((resolve) => window.setTimeout(resolve, successDelay));
      await onChanged(provider.id);
      notify({
        level: "success",
        message: "模型配置已保存。",
        dedupeKey: `model-saved:${provider.id}:${model.id}`,
      });
    } catch (error) {
      notify({
        channel: "toast",
        level: "error",
        message: errorMessage(error, "无法添加模型。"),
        dedupeKey: `${notificationKeyPrefix}:quick-add`,
      });
    } finally {
      setQuickAddState(null);
    }
  };

  const testConnection = async (model: ModelConfig): Promise<void> => {
    setSubmitting(true);
    notify({
      channel: "toast",
      level: "loading",
      message: `正在使用 ${model.displayName ?? model.modelId} 发起最小模型调用……`,
      dedupeKey: `${notificationKeyPrefix}:connection`,
    });
    try {
      const result = await window.katarune.testModelConnection({ id: model.id });
      notify({
        channel: "toast",
        level: result.success ? "success" : "error",
        message: `${result.message}（${result.latencyMs} ms）`,
        dedupeKey: `${notificationKeyPrefix}:connection`,
      });
    } catch (error) {
      notify({
        channel: "toast",
        level: "error",
        message: errorMessage(error, "连接测试失败。"),
        dedupeKey: `${notificationKeyPrefix}:connection`,
      });
    } finally {
      setSubmitting(false);
    }
  };

  const refreshVoiceCatalog = async (model: ModelConfig): Promise<void> => {
    setSubmitting(true);
    try {
      await window.katarune.refreshModelMetadata({ id: model.id });
      await onChanged(provider.id);
      notify({
        level: "success",
        message: "音色列表已刷新。",
        dedupeKey: `${notificationKeyPrefix}:metadata:${model.id}`,
      });
    } catch (error) {
      notify({
        channel: "toast",
        level: "error",
        message: errorMessage(error, "无法刷新音色列表。"),
        dedupeKey: `${notificationKeyPrefix}:metadata:${model.id}`,
      });
    } finally {
      setSubmitting(false);
    }
  };

  const deleteModel = async (model: ModelConfig): Promise<void> => {
    setSubmitting(true);
    try {
      await window.katarune.deleteModelConfig({ id: model.id });
      await onChanged(provider.id);
      notify({
        level: "success",
        message: "模型配置已删除。",
        dedupeKey: `model-deleted:${model.id}`,
      });
    } catch (error) {
      throw new Error(errorMessage(error, "无法删除模型配置。"));
    } finally {
      setSubmitting(false);
    }
  };

  const setModelEnabled = async (model: ModelConfig, enabled: boolean): Promise<void> => {
    setSubmitting(true);
    try {
      await window.katarune.updateModelConfig({
        id: model.id,
        modelType: model.modelType,
        modelId: model.modelId,
        displayName: model.displayName,
        settings: model.settings,
        enabled,
      });
      await onChanged(provider.id);
    } catch (error) {
      notify({
        channel: "toast",
        level: "error",
        message: errorMessage(error, "无法更新模型启用状态。"),
        dedupeKey: `${notificationKeyPrefix}:enabled`,
      });
    } finally {
      setSubmitting(false);
    }
  };

  const changeCategory = (value: string): void => {
    const nextCategory = findModelCategory(value);
    if (nextCategory !== undefined) setCategory(nextCategory);
  };

  const modelRows = (categoryValue: ModelCategory): React.JSX.Element => {
    const visibleModels = renderedModels.filter((model) =>
      (categoryValue === "all" || model.modelType === categoryValue) &&
      matchesSearch(searchQuery, [
        model.displayName,
        model.modelId,
      ]),
    );
    const configuredModelIds = new Set([...models, ...renderedModels].map(model => model.modelId));
    const visibleDiscoveredModels = discoveredModels.filter((model) =>
      !configuredModelIds.has(model.id) &&
      (categoryValue === "all" || model.modelType === categoryValue) &&
      matchesSearch(searchQuery, [
        model.displayName,
        model.id,
      ]),
    );

    if (visibleModels.length === 0 && visibleDiscoveredModels.length === 0) {
      return (
        <div className="grid h-full min-h-40 place-items-center px-6 text-center" data-testid="model-empty-state">
          <div className="grid gap-1">
            <p className="text-sm text-muted-foreground">{searchQuery.trim().length > 0 ? "无匹配结果" : "此分类暂无模型"}</p>
          </div>
        </div>
      );
    }

    return (
      <div className="grid gap-2">
        {visibleModels.map((model) => (
          <div
            className={`settings-model-row group/model ${PROVIDER_LIST_ROW_CLASS} text-foreground`}
            data-testid="model-row"
            data-removing={!currentIds.has(model.id) || undefined}
            inert={!currentIds.has(model.id)}
            key={model.id}
          >
            <span className="flex min-w-0 items-center gap-2">
              <span className={`truncate font-medium ${model.enabled ? "" : "text-muted-foreground"}`} title={model.displayName ?? model.modelId}>
                {model.displayName ?? model.modelId}
              </span>
              {model.enabled && !availableModelIds.has(model.id) && (
                <span className="shrink-0 rounded-full bg-muted px-1.5 py-0.5 text-[10px] text-muted-foreground">
                  不可调用
                </span>
              )}
            </span>
            <span className={PROVIDER_LIST_ID_CLASS} title={model.displayName !== null && model.displayName !== model.modelId ? model.modelId : undefined}>
              {model.displayName !== null && model.displayName !== model.modelId ? model.modelId : ""}
            </span>
            <ModelTypeIcon type={model.modelType} />
            <Switch
              size="sm"
              className="justify-self-center data-disabled:cursor-default"
              checked={model.enabled}
              disabled={submitting}
              aria-label={`${model.displayName ?? model.modelId}启用状态`}
              onCheckedChange={(enabled) => void setModelEnabled(model, enabled)}
            />
            <div className="flex w-28 items-center justify-end gap-1 opacity-0 transition-opacity pointer-events-none group-hover/model:pointer-events-auto group-hover/model:opacity-100 has-[:focus-visible]:pointer-events-auto has-[:focus-visible]:opacity-100 [@media(hover:none)]:pointer-events-auto [@media(hover:none)]:opacity-100" data-testid="model-actions">
              <TooltipIconButton
                tooltip={connectionTestTooltip(
                  model,
                  availableModelIds.has(model.id),
                )}
                onClick={() => void testConnection(model)}
                disabled={
                  submitting ||
                  !availableModelIds.has(model.id) ||
                  (model.modelType === "speechModel" &&
                    parseSpeechModelSettings(model.settings)?.defaultVoiceId == null)
                }
              >
                <PlugZapIcon aria-hidden="true" />
              </TooltipIconButton>
              {provider.providerType === "fish-audio" &&
                model.modelType === "speechModel" ? (
                  <TooltipIconButton
                    tooltip="刷新音色列表"
                    onClick={() => void refreshVoiceCatalog(model)}
                    disabled={submitting}
                  >
                    <RefreshCwIcon aria-hidden="true" />
                  </TooltipIconButton>
                ) : null}
              <TooltipIconButton data-testid="edit-model" tooltip="编辑模型" onClick={() => beginEdit(model)} disabled={submitting}><PencilIcon aria-hidden="true" /></TooltipIconButton>
              <TooltipIconButton data-testid="delete-model" tooltip="删除模型" onClick={() => setModelToDelete(model)} disabled={submitting}><Trash2Icon aria-hidden="true" /></TooltipIconButton>
            </div>
          </div>
        ))}
        {visibleDiscoveredModels.map((model) => (
          <div
            className={`discovered-model-row group/discovered relative isolate overflow-hidden ${PROVIDER_LIST_ROW_CLASS}`}
            data-add-state={quickAddState?.modelId === model.id ? quickAddState.status : undefined}
            data-testid="discovered-model-row"
            key={model.id}
          >
            <button
              className={`min-w-0 cursor-pointer truncate text-left font-medium transition-colors duration-200 motion-reduce:transition-none ${
                quickAddState?.modelId === model.id && quickAddState.status === "saved"
                  ? "text-foreground"
                  : "text-muted-foreground"
              }`}
              type="button"
              onClick={() => {
                setModelDialog({ mode: "create", modelType: model.modelType, modelId: model.id, displayName: model.displayName ?? "" });
              }}
              title={model.displayName ?? model.id}
            >
              {model.displayName ?? model.id}
            </button>
            <span
              className={`truncate font-mono text-xs transition-colors duration-200 motion-reduce:transition-none ${
                quickAddState?.modelId === model.id && quickAddState.status === "saved"
                  ? "text-foreground"
                  : "text-muted-foreground"
              }`}
              title={model.displayName !== null && model.displayName !== model.id ? model.id : undefined}
            >
              {model.displayName !== null && model.displayName !== model.id ? model.id : ""}
            </span>
            <ModelTypeIcon type={model.modelType} />
            <span aria-hidden="true" />
            <div className="flex w-28 justify-end opacity-0 transition-opacity pointer-events-none group-hover/discovered:pointer-events-auto group-hover/discovered:opacity-100 has-[:focus-visible]:pointer-events-auto has-[:focus-visible]:opacity-100 [@media(hover:none)]:pointer-events-auto [@media(hover:none)]:opacity-100">
              <TooltipIconButton
                className={quickAddState?.modelId === model.id && quickAddState.status === "saved" ? "text-foreground disabled:opacity-100" : undefined}
                data-testid="quick-add-model"
                tooltip={model.modelType === null ? "选择类别并添加" : quickAddState?.modelId === model.id && quickAddState.status === "saved" ? "已添加" : "添加此模型"}
                disabled={submitting || discovering || quickAddState !== null}
                onClick={() => void addDiscoveredModel(model)}
              >
                {quickAddState?.modelId === model.id && quickAddState.status === "saved"
                  ? <CheckIcon className="animate-in zoom-in-50 fade-in duration-200 ease-out motion-reduce:animate-none" aria-hidden="true" />
                  : <PlusIcon className={quickAddState?.modelId === model.id ? "animate-pulse motion-reduce:animate-none" : ""} aria-hidden="true" />}
              </TooltipIconButton>
            </div>
          </div>
        ))}
      </div>
    );
  };

  return (
    <>
      <Card className="min-h-[31rem] rounded-none border ring-0 lg:h-full lg:min-h-0" size="sm">
        <Tabs className="min-h-0 flex-1 gap-4" value={view} onValueChange={onViewChange}>
          <CardHeader className="flex flex-row items-center gap-2">
            <SettingsSegmentedTabsList aria-label="供应商内容" className="min-w-24 shrink-0 grid-cols-2" options={PROVIDER_VIEWS} />
            {view === "models" ? (
              <>
                <SearchInput key="model-search" data-testid="model-search" aria-label="搜索模型" placeholder="搜索模型" value={searchQuery} onChange={(event) => setSearchQuery(event.target.value)} />
                <TooltipIconButton className="size-8" data-testid="add-model" tooltip="添加模型" onClick={beginCreate} disabled={submitting || discovering || quickAddState !== null}><PlusIcon aria-hidden="true" /></TooltipIconButton>
                <TooltipIconButton className="size-8" data-testid="discover-models" tooltip="获取模型列表" onClick={() => void discoverModels()} disabled={submitting || discovering || quickAddState !== null}>
                  <DownloadIcon className={discovering ? "animate-pulse" : ""} aria-hidden="true" />
                </TooltipIconButton>
              </>
            ) : (
              <SearchInput key="tool-search" aria-label="搜索工具" placeholder="搜索工具" value={toolQuery} onChange={(event) => setToolQuery(event.target.value)} />
            )}
          </CardHeader>
          <TabsContent value="models" className="flex min-h-0 min-w-0 flex-col">
            <CardContent className="flex min-h-0 min-w-0 flex-1 flex-col">
              <Tabs className="relative min-h-0 min-w-0 flex-1" value={category} onValueChange={changeCategory}>
                {MODEL_CATEGORIES.map((item) => (
                  <TabsContent className="content-fade-in scrollbar-hidden min-h-0 overflow-y-auto pb-12" data-testid="model-list-scroll" key={item.value} value={item.value}>
                    {modelRows(item.value)}
                  </TabsContent>
                ))}
                <ModelCategoryList floating />
              </Tabs>
            </CardContent>
          </TabsContent>
          <TabsContent value="tools" className="content-fade-in flex min-h-0 min-w-0 flex-col">
            <CardContent className="flex min-h-0 min-w-0 flex-1 flex-col overflow-y-auto">
              <ProviderTools provider={provider} query={toolQuery} saving={savingTool} onToolChange={(tool, checked) => void setToolEnabled(tool, checked)} />
            </CardContent>
          </TabsContent>
        </Tabs>
      </Card>
      {modelDialog !== null && (
        <ModelDialog
          key={modelDialog.mode === "create" ? `new-${modelDialog.modelId}-${modelDialog.modelType ?? "unknown"}` : modelDialog.model.id}
          provider={provider}
          model={modelDialog.mode === "edit" ? modelDialog.model : undefined}
          initialType={modelDialog.mode === "create" ? modelDialog.modelType : modelDialog.model.modelType}
          initialModelId={modelDialog.mode === "create" ? modelDialog.modelId : undefined}
          initialDisplayName={modelDialog.mode === "create" ? modelDialog.displayName : undefined}
          onOpenChange={(open) => { if (!open) setModelDialog(null); }}
          onSaved={async () => {
            await onChanged(provider.id);
          }}
        />
      )}
      <ConfirmDialog
        open={modelToDelete !== null}
        title="删除模型"
        description={modelToDelete === null ? "" : `确定删除“${modelToDelete.displayName ?? modelToDelete.modelId}”吗？`}
        confirmLabel="删除模型"
        errorLabel="无法删除模型配置。"
        onOpenChange={(open) => { if (!open) setModelToDelete(null); }}
        onConfirm={async () => { if (modelToDelete !== null) await deleteModel(modelToDelete); }}
      />
    </>
  );
}

function EmptyModelPanel({ message, error = false }: { readonly message: string; readonly error?: boolean }): React.JSX.Element {
  const [category, setCategory] = useState<ModelCategory>("all");

  const changeCategory = (value: string): void => {
    const nextCategory = findModelCategory(value);
    if (nextCategory !== undefined) setCategory(nextCategory);
  };

  return (
    <Card className="min-h-[31rem] rounded-none border ring-0 lg:h-full lg:min-h-0" size="sm">
      <CardContent className="flex min-h-0 min-w-0 flex-1 flex-col">
        <Tabs className="relative min-h-0 min-w-0 flex-1" value={category} onValueChange={changeCategory}>
          {MODEL_CATEGORIES.map((item) => (
            <TabsContent className="content-fade-in scrollbar-hidden grid min-h-0 place-items-center overflow-y-auto px-6 pb-12 text-center text-muted-foreground" key={item.value} value={item.value}>
              <span className={error ? "text-destructive" : undefined}>{message}</span>
            </TabsContent>
          ))}
          <ModelCategoryList floating />
        </Tabs>
      </CardContent>
    </Card>
  );
}

interface ModelManagementProps {
  readonly discovery: { providerId: string; result: DiscoveredModelList } | null;
  readonly dataState: SettingsDataState;
  readonly selectedProviderId: string | null;
  readonly selectedProvider: ProviderConfig | undefined;
  readonly selectedModels: readonly ModelConfig[];
  readonly onSelectProvider: (providerId: string) => void;
  readonly onCreateProvider: () => void;
  readonly onEditProvider: (providerId: string) => void;
  readonly onDeleteProvider: (provider: ProviderConfig) => Promise<void>;
  readonly onReload: (preferredProviderId?: string) => Promise<void>;
}

export function ModelManagement({
  discovery,
  dataState,
  selectedProviderId,
  selectedProvider,
  selectedModels,
  onSelectProvider,
  onCreateProvider,
  onEditProvider,
  onDeleteProvider,
  onReload,
}: ModelManagementProps): React.JSX.Element {
  const [view, setView] = useState<ProviderView>("models");
  const providers = dataState.status === "ready" ? dataState.providers : [];
  const selectedProviderIndex = providers.findIndex(
    (provider) => provider.id === selectedProviderId,
  );

  return (
    <section className="grid w-full gap-6 lg:h-full lg:min-h-0 lg:grid-cols-[15rem_minmax(0,1fr)]" aria-labelledby="model-settings-title" data-testid="model-management">
      <Card className="rounded-none border ring-0 lg:h-full lg:min-h-0" size="sm">
        <CardHeader>
          <CardTitle style={{ alignSelf: "center", gridRow: "span 2" }}>模型供应商</CardTitle>
          <CardAction>
            <TooltipIconButton className="size-8" data-testid="add-provider" tooltip="添加模型供应商" onClick={onCreateProvider}>
              <PlusIcon aria-hidden="true" />
            </TooltipIconButton>
          </CardAction>
        </CardHeader>
        <CardContent className="flex min-h-0 flex-1 flex-col overflow-hidden" data-testid="provider-list">
          {dataState.status === "loading" && <p className="mb-3 text-sm text-muted-foreground" role="status">加载中…</p>}
          {dataState.status === "error" && <div className="grid gap-3 text-sm text-destructive" role="alert"><p>加载失败</p><details className="text-xs"><summary className="cursor-pointer">查看详情</summary><p className="mt-1 break-words">{dataState.message}</p></details><Button className="w-fit" variant="outline" onClick={() => void onReload()}>重试</Button></div>}
          {dataState.status === "ready" && providers.length === 0 && <p className="grid flex-1 place-items-center text-sm text-muted-foreground">尚未添加供应商</p>}
          <div className="scrollbar-hidden relative isolate grid min-h-0 flex-1 content-start gap-2 overflow-y-auto pr-1" data-testid="provider-list-scroll">
            {selectedProviderIndex >= 0 ? (
              <span
                aria-hidden="true"
                className="selection-indicator h-10 w-full rounded-sm"
                style={{
                  transform: `translateY(${selectedProviderIndex * 3}rem)`,
                }}
              />
            ) : null}
            {providers.map((provider) => {
              const selected = provider.id === selectedProviderId;
              return (
                <div
                  className={`group/provider relative z-[1] flex h-10 min-w-0 items-center rounded-sm transition-colors ${selected ? "text-primary-foreground" : "hover:bg-muted"}`}
                  data-testid="provider-row"
                  key={provider.id}
                >
                  <button
                    className="flex h-full min-w-0 flex-1 cursor-pointer items-center gap-2.5 px-3 text-left text-sm font-medium outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset"
                    type="button"
                    onClick={() => onSelectProvider(provider.id)}
                  >
                    <ProviderLogo
                      className="size-4 shrink-0"
                      providerType={provider.providerType}
                    />
                    <span className="min-w-0 flex-1 truncate">{provider.displayName}</span>
                  </button>
                  <div className="flex shrink-0 gap-0.5 pr-1 opacity-0 transition-opacity group-hover/provider:opacity-100 has-[:focus-visible]:opacity-100" data-testid="provider-actions">
                    <TooltipIconButton className={`size-7 ${selected ? "hover:bg-primary-foreground/15 hover:text-primary-foreground" : ""}`} data-testid="edit-provider" tooltip="编辑供应商" onClick={() => onEditProvider(provider.id)}>
                      <PencilIcon aria-hidden="true" />
                    </TooltipIconButton>
                    <TooltipIconButton className={`size-7 ${selected ? "hover:bg-primary-foreground/15 hover:text-primary-foreground" : ""}`} data-testid="delete-provider" tooltip="删除供应商" onClick={() => void onDeleteProvider(provider)}>
                      <Trash2Icon aria-hidden="true" />
                    </TooltipIconButton>
                  </div>
                </div>
              );
            })}
          </div>
        </CardContent>
      </Card>

      <div className="min-w-0 lg:h-full lg:min-h-0">
        <div className="sr-only" id="model-settings-title">模型设置</div>
        {dataState.status === "ready" && selectedProvider !== undefined ? (
          <ModelSettings
            key={selectedProvider.id}
            discovery={discovery?.providerId === selectedProvider.id ? discovery.result : null}
            provider={selectedProvider}
            models={selectedModels}
            availableModelIds={
              dataState.status === "ready"
                ? dataState.availableModelIds
                : new Set()
            }
            onChanged={onReload}
            view={view}
            onViewChange={setView}
          />
        ) : (
          <EmptyModelPanel error={dataState.status === "error"} message={dataState.status === "loading" ? "加载中…" : dataState.status === "error" ? "加载失败" : providers.length === 0 ? "尚未添加供应商" : "请选择供应商"} />
        )}
      </div>
    </section>
  );
}

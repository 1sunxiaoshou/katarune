import { useState, useEffect } from "react";
import { Check, CircleAlert, CircleMinus, LoaderCircle } from "lucide-react";
import { ConfirmDialog } from "@/components/confirm-dialog";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { PageHeader } from "@/components/page-header";
import type {
  Character,
} from "../../../shared/ipc";
import type { PackageProgress } from "../../../shared/characterPackages";
import { CharacterEditor, type CharacterSectionTab } from "./CharacterEditor";
import { CharacterPortraitPanel } from "./CharacterPortraitPanel";
import { CharacterList } from "./CharacterList";
import { useCharacterPageController } from "./useCharacterPageController";

const importStepLabels = {
  reading: ["读取导入文件", "已读取导入文件"],
  extracting: ["解包资源", "已解包资源"],
  checking: ["检查包内资源", "已检查包内资源"],
  converting: ["将 VRM 0.x 转为 1.0", "已转换为 VRM 1.0"],
  validating: ["在 Unity 中校验资源", "Unity 校验通过"],
  publishing: ["保存到资产库", "已保存到资产库"],
  activating: ["应用到当前角色", "已应用到当前角色"],
} satisfies Record<PackageProgress["phase"], [string, string]>;

interface CharacterPageProps {
  readonly onClose: () => void;
  readonly onOpenSettings: () => void;
  readonly packageRequest?: { characterId: string | null } | null;
  readonly onPackageRequestHandled?: () => void;
}

export function CharacterPage({
  onClose,
  onOpenSettings,
  packageRequest,
  onPackageRequestHandled,
}: CharacterPageProps): React.JSX.Element {
  const controller = useCharacterPageController({
    onClose,
    onOpenSettings,
  });
  const selectedCharacter = controller.selectedCharacter;
  const { importSteps, importOutcome, importCancelling } = controller;
  const currentImportStep = importSteps.at(-1);
  const canCancelImport = !importOutcome && !importCancelling
    && currentImportStep?.phase !== "publishing" && currentImportStep?.phase !== "activating";
  const [activeTab, setActiveTab] = useState<CharacterSectionTab>("basic");
  const [presentedDelete, setPresentedDelete] = useState(controller.deleteCandidate);
  if (controller.deleteCandidate !== null && controller.deleteCandidate !== presentedDelete) {
    setPresentedDelete(controller.deleteCandidate);
  }
  const openAppearance = async (character: Character): Promise<void> => {
    if (await controller.selectCharacter(character.id)) setActiveTab("appearance");
  };
  useEffect(() => {
    if (!packageRequest || !selectedCharacter) return;
    const target = packageRequest.characterId ? controller.characters.find(c => c.id === packageRequest.characterId) : selectedCharacter;
    if (!target) {
      onPackageRequestHandled?.();
      return;
    }
    void controller.selectCharacter(target.id).then(selected => {
      if (selected) setActiveTab("appearance");
      onPackageRequestHandled?.();
    });
  }, [packageRequest, selectedCharacter, controller.characters, controller.selectCharacter, onPackageRequestHandled]);

  return (
    <main
      className="character-studio"
      data-testid="character-page"
      id="main-content"
    >
      <PageHeader title="角色" onBack={() => void controller.leave("chat")} backTestId="character-back" />

      {controller.error !== null ? (
        <div className="character-page-error" role="alert">
          <p>{controller.error}</p>
          <Button variant="outline" onClick={onClose}>
            返回聊天
          </Button>
        </div>
      ) : selectedCharacter === undefined ? (
        <div className="character-page-loading" role="status">
          正在读取角色配置……
        </div>
      ) : (
        <div className="character-layout">
          <div className="character-stage">
            <CharacterEditor
              activeTab={activeTab}
              availableModelIds={controller.availableModelIds}
              avatarActions={controller.avatarActions}
              avatarModels={controller.avatarModels}
              busyAssetMutation={controller.busyAssetMutation}
              character={selectedCharacter}
              characterAssetState={controller.characterAssetState}
              focusName={
                controller.focusNameId === selectedCharacter.id
              }
              models={controller.models}
              onClearPortrait={() =>
                void controller.clearCharacterPortrait(selectedCharacter.id)
              }
              onClearThumbnail={() =>
                void controller.clearCharacterThumbnail(selectedCharacter.id)
              }
              onDeleteAction={(actionId) =>
                void controller.deleteAvatarAction(actionId)
              }
              onDeleteModel={(modelId) =>
                void controller.deleteAvatarModel(modelId)
              }
              onFocusNameHandled={controller.clearFocusName}
              onImportActionPack={() =>
                void controller.importActionPack(selectedCharacter.id)
              }
              onImportModel={() =>
                void controller.importAvatarModel(selectedCharacter.id)
              }
              onImportSingleAction={controller.importSingleAction}
              onPickActionFile={controller.pickActionImportFile}
              onReplacePortrait={() =>
                void controller.replaceCharacterPortrait(selectedCharacter.id)
              }
              onReplaceThumbnail={() =>
                void controller.replaceCharacterThumbnail(selectedCharacter.id)
              }
              onSelectModel={(modelId) =>
                void controller.setCharacterModel(selectedCharacter.id, modelId)
              }
              onSetIdleBase={(actionId) =>
                void controller.setCharacterIdleBase(selectedCharacter.id, actionId)
              }
              onTabChange={setActiveTab}
              onToggleActionMount={(actionId, mounted, role) =>
                void controller.setCharacterActionMount(
                  selectedCharacter.id,
                  actionId,
                  mounted,
                  role,
                )
              }
              onUpdateAction={controller.updateAvatarAction}
              providers={controller.providers}
              onCharacterUpdated={controller.updateCharacter}
              onOpenSettings={() => void controller.leave("settings")}
            />
            <CharacterPortraitPanel character={selectedCharacter} />
          </div>
          <CharacterList
            characters={controller.characters}
            creating={controller.creating}
            importing={controller.importingCharacter}
            exporting={controller.exportingCharacterId !== null}
            isDeleteDisabled={() => controller.characters.length <= 1}
            onCreate={() => void controller.createCharacter()}
            onImport={() => void controller.importCharacter()}
            onExport={(character) => void controller.exportCharacter(character.id)}
            onDeleteRequest={(character) =>
              void controller.requestCharacterDelete(character)
            }
            onOpenAppearance={openAppearance}
            selectedId={selectedCharacter.id}
            scrollToId={controller.focusNameId}
            onSelect={(id) => void controller.selectCharacter(id)}
          />
        </div>
      )}
      <ConfirmDialog
        open={controller.deleteCandidate !== null}
        title={
          presentedDelete === null
            ? "删除角色？"
            : `删除「${presentedDelete.character.name}」？`
        }
        description={
          presentedDelete === null ? (
            ""
          ) : presentedDelete.threadCount === 0 ? (
            "将永久删除该角色配置，此操作无法撤销。"
          ) : (
            <>
              将永久删除该角色及{" "}
              <span className="font-medium text-foreground">
                {presentedDelete.threadCount} 个会话
              </span>
              中的全部消息，此操作无法撤销。
              <span className="mt-1.5 block text-xs text-muted-foreground/80">
                工作区中的本地文件仍会保留。
              </span>
            </>
          )
        }
        confirmLabel="删除角色"
        pendingLabel="正在删除…"
        errorLabel="删除角色失败，请重试。"
        onOpenChange={(open) => {
          if (!open) controller.clearDeleteCandidate();
        }}
        onConfirm={controller.confirmCharacterDelete}
      />
      <Dialog
        open={controller.importTask !== null && (importSteps.length > 0 || importOutcome !== null)}
        onOpenChange={(open) => {
          if (!open && importOutcome) controller.dismissImport();
        }}
      >
        <DialogContent
          className="sm:max-w-sm"
          showCloseButton={false}
          data-testid="character-import-dialog"
        >
          <DialogHeader>
            <DialogTitle>
              {importOutcome?.kind === "failed" ? "导入失败"
                : importOutcome?.kind === "cancelled" ? "已取消导入"
                : controller.importTask === "model"
                ? "正在导入 3D 模型"
                : controller.importTask === "actionPack"
                  ? "正在导入动作包"
                  : "正在导入角色"}
            </DialogTitle>
            <DialogDescription className="sr-only">显示导入步骤与当前状态。</DialogDescription>
          </DialogHeader>
          <ol className="max-h-64 space-y-1 overflow-y-auto text-sm">
            {importSteps.map((step, index) => {
              const done = index < importSteps.length - 1;
              const Icon = done ? Check : importOutcome?.kind === "failed" ? CircleAlert
                : importOutcome?.kind === "cancelled" ? CircleMinus : LoaderCircle;
              return (
                <li key={step.phase} data-phase={step.phase} aria-current={done ? undefined : "step"}
                  className={`flex min-h-9 items-center gap-2.5 rounded-md px-2 ${done ? "text-muted-foreground" : "bg-muted text-foreground"}`}>
                  <Icon aria-hidden="true" className={`size-4 shrink-0 ${!done && !importOutcome ? "motion-safe:animate-spin" : ""}`} />
                  <span>{importStepLabels[step.phase][done ? 1 : 0]}</span>
                  {step.phase === "extracting" && (
                    <span className="ml-auto shrink-0 tabular-nums text-muted-foreground">{step.files} 个文件</span>
                  )}
                </li>
              );
            })}
          </ol>
          <div role="status" className={`text-sm ${importOutcome?.kind === "failed" ? "text-destructive"
            : importOutcome || importCancelling ? "text-muted-foreground" : "sr-only"}`}>
            {importOutcome?.kind === "failed" ? importOutcome.message
              : importOutcome?.kind === "cancelled" ? "本次导入已取消。"
              : importCancelling ? "正在取消并清理暂存文件……"
              : currentImportStep && importStepLabels[currentImportStep.phase][0]}
          </div>
          <DialogFooter>
            <Button
              type="button"
              variant={importOutcome ? "default" : "ghost"}
              disabled={!importOutcome && !canCancelImport}
              data-testid={importOutcome ? "character-import-dismiss" : "character-import-cancel"}
              onClick={importOutcome ? controller.dismissImport : controller.cancelImportCharacter}
            >
              {importOutcome ? "关闭" : importCancelling ? "正在取消…" : "取消"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </main>
  );
}

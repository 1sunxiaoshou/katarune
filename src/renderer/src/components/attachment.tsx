"use client";

import {
  type PropsWithChildren,
  useState,
  useEffect,
  type FC,
  isValidElement,
} from "react";
import {
  XIcon,
  PlusIcon,
  FileText,
  Loader2Icon,
  AlertCircleIcon,
} from "lucide-react";
import {
  AttachmentPrimitive,
  ComposerPrimitive,
  MessagePrimitive,
  useAuiState,
  useAui,
} from "@assistant-ui/react";
import {
  Tooltip,
  TooltipContent,
  TooltipProvider,
  TooltipTrigger,
} from "@/components/ui/tooltip";
import { Dialog, DialogTrigger } from "@/components/ui/dialog";
import { ImagePreviewDialogContent } from "@/components/image-preview-dialog";
import { TooltipIconButton } from "@/components/tooltip-icon-button";
import { cn } from "@/lib/utils";
import { ChatFileLink, formatFileSize } from "../chat/ChatFileLink";
import { parseAssetUrl } from "../../../shared/assets";
import { PickedAttachment } from "../chat/KataruneAttachmentAdapter";
import { notify } from "../notifications/notificationCenter";
import { useCharacterSession } from "../characters/CharacterSessionProvider";

const useAttachmentSrc = () => {
  return useAuiState((s): string | undefined => {
    if (s.attachment.type !== "image") return undefined;
    return s.attachment.content?.find((part) => part.type === "image")?.image;
  });
};

const AttachmentPreviewDialog: FC<PropsWithChildren> = ({ children }) => {
  const src = useAttachmentSrc();

  if (!src) return children;

  return (
    <Dialog>
      <DialogTrigger
        nativeButton={false}
        className="aui-attachment-preview-trigger hover:bg-accent/50 cursor-pointer transition-colors"
        render={isValidElement(children) ? children : <button type="button" />}
      />
      <ImagePreviewDialogContent
        src={src}
        title="Image Attachment Preview"
        unavailableMessage="图片不可用，原文件可能已移动或删除，请重新添加。"
      />
    </Dialog>
  );
};

const AttachmentThumb: FC = () => {
  const src = useAttachmentSrc();
  const [failed, setFailed] = useState(false);
  if (failed) return <span className="flex size-full items-center justify-center p-2 text-xs text-muted-foreground">图片不可用</span>;

  if (src) {
    return (
      <img
        src={src}
        alt="Attachment preview"
        className="aui-attachment-tile-image block size-full object-cover"
        onError={() => setFailed(true)}
      />
    );
  }

  return (
    <div className="aui-attachment-tile-fallback flex size-full items-center justify-center">
      <FileText className="aui-attachment-tile-fallback-icon text-muted-foreground size-8" />
    </div>
  );
};

const AttachmentUI: FC = () => {
  const aui = useAui();
  const isComposer = aui.attachment.source !== "message";
  const attachment = useAuiState(s => s.attachment);
  const { activeCharacter } = useCharacterSession();
  const threadId = useAuiState(s => s.threadListItem.remoteId);
  const filePart = attachment.content?.find(part => part.type === "file");
  const assetId = filePart && typeof filePart.data === "string" ? parseAssetUrl(filePart.data) : null;
  const [storedSize, setStoredSize] = useState<number | undefined>();
  useEffect(() => {
    setStoredSize(undefined);
    if (isComposer || !assetId || !threadId) return;
    let active = true;
    void window.katarune.accessChatFile({ characterId: activeCharacter.id, threadId, source: { attachmentId: assetId }, action: "info" }).then(file => { if (active) setStoredSize(file.byteSize); }).catch(() => {});
    return () => { active = false; };
  }, [isComposer, assetId, threadId, activeCharacter.id]);

  const typeLabel = useAuiState((s) => {
    const type = s.attachment.type;
    switch (type) {
      case "image":
        return "Image";
      case "document":
        return "Document";
      case "file":
        return "File";
      default:
        return type;
    }
  });

  const uploadState = useAuiState((s) =>
    s.attachment.status.type === "running"
      ? "uploading"
      : s.attachment.status.type === "incomplete" &&
          s.attachment.status.reason === "error"
        ? "error"
        : undefined,
  );
  const isUploading = uploadState === "uploading";
  const isError = uploadState === "error";

  const errorMessage = useAuiState((s) =>
    s.attachment.status.type === "incomplete" &&
    s.attachment.status.reason === "error"
      ? (s.attachment.status.message ?? "Upload failed")
      : undefined,
  );

  if (attachment.type !== "image") {
    const byteSize = attachment.file?.size ?? storedSize;
    const card = <><FileText className="size-5 shrink-0 text-muted-foreground" /><span className="min-w-0 text-left"><span className="block truncate text-xs font-medium">{attachment.name}</span><span className="block text-[11px] text-muted-foreground">{attachment.name.split(".").pop()?.toUpperCase() ?? "文件"}{byteSize !== undefined ? ` · ${formatFileSize(byteSize)}` : ""}</span></span></>;
    const style = "flex w-52 max-w-full items-center gap-2 rounded-lg border bg-muted/40 px-3 py-2 pr-7";
    return <AttachmentPrimitive.Root className="aui-attachment-root relative shrink-0">
      {isComposer || !assetId ? <div className={style}>{card}</div> : <ChatFileLink source={{ attachmentId: assetId }} className={style}>{card}</ChatFileLink>}
      {isUploading && <span role="status" className="text-xs">正在添加…</span>}
      {isError && <span role="alert" className="text-xs text-destructive">{errorMessage}</span>}
      {isComposer && <AttachmentRemove />}
    </AttachmentPrimitive.Root>;
  }

  return (
    <TooltipProvider>
      <Tooltip>
        <AttachmentPrimitive.Root
          className="aui-attachment-root relative"
        >
          <AttachmentPreviewDialog>
            <TooltipTrigger
              render={
                <div
                  className={cn(
                    "aui-attachment-tile bg-muted relative size-14 cursor-pointer overflow-hidden rounded-[calc(var(--composer-radius)-var(--composer-padding))] border transition-opacity hover:opacity-75",
                    isError && "border-destructive",
                  )}
                  role="button"
                  tabIndex={0}
                  aria-label={`${typeLabel} attachment${
                    isError
                      ? ", upload failed"
                      : isUploading
                        ? ", uploading"
                        : ""
                  }`}
                />
              }
            >
              <AttachmentThumb />
              {isUploading && (
                <div
                  aria-hidden="true"
                  className="aui-attachment-tile-uploading bg-background/60 absolute inset-0 flex items-center justify-center backdrop-blur-[1px]"
                >
                  <Loader2Icon className="text-muted-foreground size-5 animate-spin" />
                </div>
              )}
              {isError && (
                <div
                  aria-hidden="true"
                  className="aui-attachment-tile-error bg-destructive/10 absolute inset-0 flex items-center justify-center"
                >
                  <AlertCircleIcon className="text-destructive size-5" />
                </div>
              )}
            </TooltipTrigger>
          </AttachmentPreviewDialog>
          {isComposer && <AttachmentRemove />}
        </AttachmentPrimitive.Root>
        <TooltipContent side="top">
          <AttachmentPrimitive.Name />
          {errorMessage && (
            <p className="aui-attachment-error-message">{errorMessage}</p>
          )}
        </TooltipContent>
      </Tooltip>
    </TooltipProvider>
  );
};

const AttachmentRemove: FC = () => {
  return (
    <AttachmentPrimitive.Remove
      render={
        <TooltipIconButton
          tooltip="移除附件"
          className="aui-attachment-tile-remove text-muted-foreground hover:[&_svg]:text-destructive absolute end-1.5 top-1.5 size-3.5 rounded-full bg-white opacity-100 shadow-sm hover:bg-white! [&_svg]:text-black"
          side="top"
        />
      }
    >
      <XIcon className="aui-attachment-remove-icon size-3 dark:stroke-[2.5px]" />
    </AttachmentPrimitive.Remove>
  );
};

export const UserMessageAttachments: FC = () => {
  return (
    <div className="aui-user-message-attachments-end col-span-full col-start-1 row-start-1 flex w-full flex-row justify-end gap-2">
      <MessagePrimitive.Attachments>
        {() => <AttachmentUI />}
      </MessagePrimitive.Attachments>
    </div>
  );
};

export const ComposerAttachments: FC = () => {
  return (
    <div className="aui-composer-attachments flex w-full flex-row items-center gap-2 overflow-x-auto empty:hidden">
      <ComposerPrimitive.Attachments>
        {() => <AttachmentUI />}
      </ComposerPrimitive.Attachments>
    </div>
  );
};

export const ComposerAddAttachment: FC = () => {
  const aui = useAui();
  const editing = useAuiState(s => s.composer.isEditing);
  const [picking, setPicking] = useState(false);
  const pick = async () => {
    setPicking(true);
    try {
      const files = await window.katarune.pickChatAttachments();
      await Promise.allSettled(files.map(file => aui.composer().addAttachment(new PickedAttachment(file))));
    } catch {
      notify({ level: "error", message: "无法选择附件，请重试。" });
    } finally {
      setPicking(false);
    }
  };
  return (
    <TooltipIconButton
      type="button"
      tooltip="添加附件"
      side="bottom"
      disabled={!editing || picking}
      onClick={() => void pick()}
      className="aui-composer-add-attachment hover:bg-muted-foreground/15 dark:hover:bg-muted-foreground/30 size-7 rounded-full p-1 text-xs font-semibold"
      aria-label="添加附件"
    >
      <PlusIcon className="aui-attachment-add-icon size-4.5 stroke-[1.5px]" />
    </TooltipIconButton>
  );
};

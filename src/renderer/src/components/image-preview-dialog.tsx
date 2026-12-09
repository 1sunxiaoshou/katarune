import { useState } from "react";
import { DialogContent, DialogTitle } from "@/components/ui/dialog";
import { cn } from "@/lib/utils";

interface ImagePreviewDialogContentProps {
  readonly src: string;
  readonly title: string;
  readonly unavailableMessage?: string;
}

export function ImagePreviewDialogContent({
  src,
  title,
  unavailableMessage = "图片不可用。",
}: ImagePreviewDialogContentProps): React.JSX.Element {
  return (
    <DialogContent className="aui-attachment-preview-dialog-content [&>button]:bg-foreground/60 [&_svg]:text-background [&>button]:hover:[&_svg]:text-destructive p-2 sm:max-w-3xl [&>button]:rounded-full [&>button]:p-1 [&>button]:opacity-100 [&>button]:ring-0!">
      <DialogTitle className="aui-sr-only sr-only">{title}</DialogTitle>
      <div className="aui-attachment-preview bg-background relative mx-auto flex max-h-[80dvh] w-full items-center justify-center overflow-hidden">
        <PreviewImage key={src} src={src} alt={title} unavailableMessage={unavailableMessage} />
      </div>
    </DialogContent>
  );
}

function PreviewImage({
  src,
  alt,
  unavailableMessage,
}: {
  readonly src: string;
  readonly alt: string;
  readonly unavailableMessage: string;
}): React.JSX.Element {
  const [status, setStatus] = useState<"loading" | "loaded" | "failed">("loading");
  if (status === "failed") {
    return <p role="alert" className="p-4 text-sm text-muted-foreground">{unavailableMessage}</p>;
  }
  return (
    <img
      src={src}
      alt={alt}
      className={cn(
        "block h-auto max-h-[80vh] w-auto max-w-full object-contain",
        status === "loaded"
          ? "aui-attachment-preview-image-loaded"
          : "aui-attachment-preview-image-loading invisible",
      )}
      onLoad={() => setStatus("loaded")}
      onError={() => setStatus("failed")}
    />
  );
}

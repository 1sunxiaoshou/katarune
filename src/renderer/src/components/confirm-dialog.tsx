import { useState, type FormEvent, type ReactNode } from "react";
import { notify } from "../notifications";
import { Form } from "./form";

import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";

interface ConfirmDialogProps {
  readonly open: boolean;
  readonly title: string;
  readonly description: ReactNode;
  readonly confirmLabel: string;
  readonly pendingLabel?: string;
  readonly errorLabel?: string;
  readonly onOpenChange: (open: boolean) => void;
  readonly onConfirm: () => Promise<void>;
}

export function ConfirmDialog({
  open,
  title,
  description,
  confirmLabel,
  pendingLabel = "处理中…",
  errorLabel = "操作失败，请重试。",
  onOpenChange,
  onConfirm,
}: ConfirmDialogProps): React.JSX.Element {
  const [pending, setPending] = useState(false);

  const submit = async (event: FormEvent<HTMLFormElement>): Promise<void> => {
    event.preventDefault();
    setPending(true);
    try {
      await onConfirm();
      onOpenChange(false);
    } catch (cause) {
      notify({ level: "error", message: cause instanceof Error ? cause.message : errorLabel });
    } finally {
      setPending(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={(nextOpen) => { if (!pending) onOpenChange(nextOpen); }}>
      <DialogContent
        className="rounded-2xl p-6 shadow-lg sm:max-w-[400px]"
        data-testid="confirm-dialog"
        showCloseButton={false}
      >
        <Form className="grid gap-6" onSubmit={(event) => void submit(event)}>
          <DialogHeader className="gap-2.5">
            <DialogTitle className="text-[16px] leading-snug font-semibold tracking-[-0.01em] break-words">
              {title}
            </DialogTitle>
            <DialogDescription className="text-[13.5px] leading-relaxed text-muted-foreground">
              {description}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter className="gap-2.5 pt-0">
            <Button
              className="h-9 rounded-lg px-4"
              data-testid="confirm-dialog-cancel"
              type="button"
              variant="outline"
              disabled={pending}
              onClick={() => onOpenChange(false)}
            >
              取消
            </Button>
            <Button
              className="h-9 rounded-lg px-4"
              data-testid="confirm-dialog-confirm"
              type="submit"
              variant="destructive"
              disabled={pending}
            >
              {pending ? pendingLabel : confirmLabel}
            </Button>
          </DialogFooter>
        </Form>
      </DialogContent>
    </Dialog>
  );
}

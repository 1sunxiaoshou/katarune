import { Toast } from "@base-ui/react/toast";
import {
  CheckCircle2Icon,
  CircleAlertIcon,
  CopyIcon,
  InfoIcon,
  LoaderCircleIcon,
  TriangleAlertIcon,
  XIcon,
  type LucideIcon,
} from "lucide-react";

import { toastManager, type ToastNotificationData } from "./notificationCenter";
import type { NotificationLevel } from "./types";
import { tooltipSurfaceClassName, tooltipArrowClassName } from "@/components/ui/tooltip";
import { cn } from "@/lib/utils";

const LEVEL_ICONS: Readonly<Record<NotificationLevel, LucideIcon>> = {
  success: CheckCircle2Icon,
  info: InfoIcon,
  warning: TriangleAlertIcon,
  error: CircleAlertIcon,
  loading: LoaderCircleIcon,
};

function IncidentDetails({ incidentId, className }: { incidentId: string; className?: string }): React.JSX.Element {
  return (
    <div className={cn("mt-2 flex items-center justify-end gap-1 text-xs text-muted-foreground", className)}>
      <span className="min-w-0 text-right wrap-anywhere font-mono">{incidentId}</span>
      <button
        type="button"
        className="pointer-events-auto inline-flex size-6 shrink-0 items-center justify-center rounded-md hover:bg-muted hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
        aria-label="复制故障编号"
        title="复制"
        onClick={() => { void navigator.clipboard.writeText(incidentId).catch(() => {}); }}
      >
        <CopyIcon className="size-3.5" aria-hidden="true" />
      </button>
    </div>
  );
}

function NotificationViewport(): React.JSX.Element {
  const { toasts } = Toast.useToastManager<ToastNotificationData>();
  return (
    <Toast.Portal>
      <Toast.Viewport
        className="pointer-events-none fixed top-[calc(var(--app-titlebar-height,0px)+1rem)] right-4 z-100 flex w-[min(22.5rem,calc(100vw-2rem))] flex-col gap-2 outline-none"
        data-testid="notification-viewport"
      >
        {toasts.map((toast) => {
          const level = toast.data?.level ?? "info";
          const incidentId = toast.data?.incidentId;
          if (toast.positionerProps?.anchor) {
            return <Toast.Positioner key={toast.id} toast={toast} className="z-110 w-max max-w-[min(20rem,calc(100vw-2rem))] data-anchor-hidden:hidden">
              <Toast.Root toast={toast} data-testid="notification-toast" data-anchored="true" data-level={level}
                className={cn(tooltipSurfaceClassName, "max-w-full bg-destructive text-white shadow-sm transition-opacity duration-100 data-[starting-style]:opacity-0 data-[ending-style]:opacity-0 data-[limited]:hidden motion-reduce:transition-none dark:text-zinc-950")}>
                <Toast.Content>
                  <Toast.Description className="whitespace-pre-wrap wrap-anywhere" />
                  {incidentId && <IncidentDetails incidentId={incidentId} className="text-white/85 dark:text-zinc-950/80" />}
                </Toast.Content>
                <Toast.Arrow className={cn(tooltipArrowClassName, "bg-destructive fill-destructive")} />
              </Toast.Root>
            </Toast.Positioner>;
          }
          const Icon = LEVEL_ICONS[level];
          return (
            <Toast.Root
              className="pointer-events-auto rounded-xl border bg-popover text-popover-foreground shadow-lg transition-[opacity,transform] duration-200 ease-out data-[ending-style]:translate-x-2 data-[ending-style]:opacity-0 data-[limited]:hidden data-[starting-style]:-translate-y-2 data-[starting-style]:opacity-0 motion-reduce:transition-none"
              data-level={level}
              data-testid="notification-toast"
              key={toast.id}
              swipeDirection="right"
              toast={toast}
            >
              <Toast.Content className="p-3">
                <div className="flex items-center gap-3">
                  <div className="flex min-w-0 flex-1 items-start gap-3">
                    <Icon
                      className={`mt-0.5 size-4 shrink-0 ${
                        level === "error" ? "text-destructive" : "text-muted-foreground"
                      } ${level === "loading" ? "animate-spin motion-reduce:animate-none" : ""}`}
                      aria-hidden="true"
                    />
                    <div className="min-w-0 flex-1">
                      <Toast.Title className="font-medium leading-5 wrap-anywhere" />
                      <Toast.Description className="text-sm leading-5 wrap-anywhere text-muted-foreground" />
                      {toast.actionProps !== undefined && (
                        <Toast.Action className="mt-2 inline-flex h-7 items-center justify-center rounded-md border bg-background px-2.5 text-xs font-medium outline-none hover:bg-accent focus-visible:ring-2 focus-visible:ring-ring" />
                      )}
                    </div>
                  </div>
                  <Toast.Close
                    className="inline-flex size-8 shrink-0 items-center justify-center self-start rounded-md text-muted-foreground outline-none hover:bg-accent hover:text-accent-foreground focus-visible:ring-2 focus-visible:ring-ring"
                    aria-label="关闭通知"
                  >
                    <XIcon className="size-4" aria-hidden="true" />
                  </Toast.Close>
                </div>
                {incidentId && <IncidentDetails incidentId={incidentId} />}
              </Toast.Content>
            </Toast.Root>
          );
        })}
      </Toast.Viewport>
    </Toast.Portal>
  );
}

export function NotificationProvider({
  children,
}: {
  readonly children: React.ReactNode;
}): React.JSX.Element {
  return (
    <Toast.Provider limit={3} timeout={4_000} toastManager={toastManager}>
      {children}
      <NotificationViewport />
    </Toast.Provider>
  );
}

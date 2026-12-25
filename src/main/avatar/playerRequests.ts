import type { AvatarReply } from "../../shared/avatar";

export type SelectionReply = Extract<AvatarReply, { type: "selection" }>;
type Owner = "chat" | "manual" | "control" | "selection";
type Pending = {
  owner: Owner;
  started?: () => void;
  resolve: (reply?: SelectionReply) => void;
  reject: (error: Error) => void;
  cleanup: () => void;
};

// Take before invoking callbacks so a terminal event or shutdown can only
// release a request once. Selection work must not block the visible avatar.
export class PlayerRequests {
  private readonly entries = new Map<string, Pending>();

  get busy() { return [...this.entries.values()].some(entry => entry.owner !== "selection"); }

  set(id: string, entry: Pending) {
    if (this.entries.has(id)) throw new Error("重复的角色请求。");
    this.entries.set(id, entry);
  }

  finish(id: string, error?: Error, reply?: SelectionReply): boolean {
    const request = this.entries.get(id);
    if (!request) return false;
    this.entries.delete(id);
    request.cleanup();
    if (error) request.reject(error);
    else request.resolve(reply);
    return true;
  }

  speech(reply: Extract<AvatarReply, { type: "speech" }>): boolean {
    const request = this.entries.get(reply.id);
    if (!request) return false;
    if (reply.status === "started") {
      request.started?.();
      delete request.started;
      return true;
    }
    return this.finish(reply.id, reply.status === "completed" ? undefined : new Error(reply.error || "语音播放已停止。"));
  }

  release(error: Error, scope: "chat" | "instance" | "connection") {
    for (const [id, request] of [...this.entries]) {
      if (scope === "connection" || request.owner === "chat" || (scope === "instance" && request.owner === "manual"))
        this.finish(id, error);
    }
  }
}

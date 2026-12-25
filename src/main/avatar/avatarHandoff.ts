import { randomUUID } from "node:crypto";
import type { AvatarBinding, AvatarStatus } from "../../shared/avatar";
import type { RuntimeCharacterPackage } from "../../shared/characterPackages";
import type { PlayerConnection } from "./playerConnection";
import type { PlayerRequests, SelectionReply } from "./playerRequests";

export type Selection = {
  id: string;
  binding: AvatarBinding;
  controller: AbortController;
  committing: boolean;
};

export function sameBinding(left: AvatarBinding | null | undefined, right: AvatarBinding) {
  return left?.characterId === right.characterId && left.threadId === right.threadId;
}

class UnconfirmedCommit extends Error {}

export class AvatarHandoff {
  private latest: Selection | undefined;
  private operation: Promise<AvatarStatus> | undefined;

  constructor(
    private readonly pending: PlayerRequests,
    private readonly changed: () => void,
  ) {}

  get target() { return this.latest?.binding; }
  get running() { return this.operation; }

  choose(binding: AvatarBinding, apply: (choice: Selection) => Promise<void>, status: () => AvatarStatus) {
    if (this.operation && sameBinding(this.target, binding)) return this.operation;
    const previous = this.operation;
    if (!this.latest?.committing) this.latest?.controller.abort();
    const choice = { id: randomUUID(), binding, controller: new AbortController(), committing: false };
    this.latest = choice;
    // A commit already on the wire must be reconciled before any later choice.
    const run = async () => {
      try {
        if (this.latest === choice) await apply(choice);
      } catch (error) {
        if (!choice.controller.signal.aborted || this.latest === undefined) throw error;
      } finally {
        if (this.latest === choice) {
          this.latest = undefined;
          this.operation = undefined;
          this.changed();
        }
      }
      return status();
    };
    this.operation = (previous ?? Promise.resolve()).then(run, run);
    this.changed();
    return this.operation;
  }

  stop() {
    this.latest?.controller.abort(new Error("角色选择已停止。"));
    this.latest = undefined;
    this.operation = undefined;
  }

  async prepare(socket: PlayerConnection, choice: Selection, pack: RuntimeCharacterPackage) {
    try {
      const reply = await this.exchange(socket, choice, "prepare-package", JSON.stringify(pack));
      if (reply.state !== "prepared" || reply.selectionId !== choice.id || reply.packageId !== pack.id || reply.version !== pack.version)
        throw new Error("候选角色版本不匹配。");
      return reply;
    } catch (error) {
      this.cancel(socket, choice);
      throw error;
    }
  }

  cancel(socket: PlayerConnection, choice: Selection) {
    if (socket.connected) socket.send({ operation: "cancel-prepare", selectionId: choice.id });
  }

  async commit(socket: PlayerConnection, choice: Selection, candidate: SelectionReply, epoch: number, fail: (message: string) => void) {
    let actual: SelectionReply;
    try {
      actual = await this.exchange(socket, choice, "commit-package", String(epoch));
    } catch (error) {
      if (!(error instanceof UnconfirmedCommit)) throw error;
      try {
        actual = await this.exchange(socket, choice, "query-selection", choice.id);
      } catch (queryError) {
        fail("无法确认角色切换结果，请手动重试。");
        throw queryError;
      }
    }
    if (actual.state !== "committed" || actual.instanceId !== candidate.instanceId ||
        actual.selectionId !== choice.id || actual.packageId !== candidate.packageId || actual.version !== candidate.version) {
      const message = "角色实例与确认版本不匹配，请手动重试。";
      fail(message);
      throw new Error(message);
    }
    return actual;
  }

  private exchange(socket: PlayerConnection, choice: Selection, operation: string, value: string) {
    const id = randomUUID();
    const signal = choice.controller.signal;
    signal.throwIfAborted();
    return new Promise<SelectionReply>((resolve, reject) => {
      const abort = () => this.pending.finish(id, new Error("角色选择已取消。"));
      const timer = setTimeout(() => this.pending.finish(id, operation === "commit-package"
        ? new UnconfirmedCommit() : new Error("角色准备或确认超时。")), operation === "prepare-package" ? 120_000 : 5_000);
      this.pending.set(id, {
        owner: "selection",
        resolve: reply => reply ? resolve(reply) : reject(operation === "commit-package"
          ? new UnconfirmedCommit() : new Error("角色切换回执缺少实例信息。")),
        reject,
        cleanup: () => { clearTimeout(timer); signal.removeEventListener("abort", abort); },
      });
      signal.addEventListener("abort", abort, { once: true });
      socket.send({ id, operation, selectionId: choice.id, value });
    });
  }
}

import { spawn, type ChildProcess } from "node:child_process";
import { randomUUID } from "node:crypto";
import { mkdirSync, writeFileSync } from "node:fs";
import { createServer, type Server, type Socket } from "node:net";
import { dirname, join } from "node:path";
import { AVATAR_PROTOCOL, avatarReplySchema, type AvatarReply } from "../../shared/avatar";
import type { AvatarVideo } from "../../shared/avatarVideo";
import type { RuntimeCharacterPackage } from "../../shared/characterPackages";
import { diagnostic } from "../diagnostics/logger";

const maxReplyBytes = 2 * 1024 ** 2;
const maxWriteQueue = 8 * 1024 ** 2;

interface PlayerOptions {
  executable: string;
  directory: string;
  pack: RuntimeCharacterPackage | undefined;
  video: AvatarVideo | undefined;
  receive: (reply: AvatarReply) => void;
  failure: (message: string) => void;
}

// One private pipe per process. A socket from another generation can never
// satisfy this process's outstanding requests.
export class PlayerConnection {
  readonly source = { source: "unity" as const, processInstanceId: randomUUID() };
  private readonly server: Server;
  private child: ChildProcess | undefined;
  private channel?: Socket;
  epoch = 0;
  private accepted = false;
  private closed = false;

  constructor(private readonly options: PlayerOptions) {
    this.server = createServer(socket => this.attach(socket));
    this.server.on("error", () => this.fail("无法建立 Unity 本机连接。"));
  }

  start(): void {
    const { directory, executable, pack, video } = this.options;
    const pipe = "katarune-avatar-" + randomUUID();
    this.server.listen("\\\\.\\pipe\\" + pipe, () => {
      if (this.closed) return;
      try {
        mkdirSync(directory, { recursive: true });
        const descriptor = join(directory, "avatar-package.json");
        if (pack) writeFileSync(descriptor, JSON.stringify(pack));
        const child = spawn(executable, ["-screen-fullscreen", "1", "-window-mode", "borderless", "-nolog"], {
          cwd: dirname(executable), windowsHide: true, stdio: "ignore",
          env: {
            ...process.env,
            KATARUNE_AVATAR_VIDEO: JSON.stringify(video),
            KATARUNE_DIAGNOSTICS_FALLBACK: join(directory, "unity-fallback.jsonl"),
            KATARUNE_AVATAR_PIPE: pipe,
            KATARUNE_AVATAR_CONNECTION: this.source.processInstanceId,
            KATARUNE_CHARACTER_PACKAGE: pack ? descriptor : "",
          },
        });
        this.child = child;
        child.on("error", error => {
          if (this.closed) return;
          diagnostic("error", "unity.start-failed", {}, error, this.source);
          this.fail("Unity 无法启动。");
        });
        child.on("exit", code => {
          if (this.closed) return;
          this.child = undefined;
          diagnostic("error", "unity.exited", { exitCode: code ?? -1 }, undefined, this.source);
          this.fail("Unity 已退出。");
        });
      } catch (error) {
        diagnostic("error", "unity.launch-failed", {}, error, this.source);
        this.fail("Unity 无法启动或日志目录不可写。");
      }
    });
  }

  private attach(socket: Socket): void {
    if (this.closed || this.channel) { socket.destroy(); return; }
    this.channel = socket;
    let buffer = "";
    socket.setEncoding("utf8");
    socket.on("error", () => this.fail("Unity 连接失败。"));
    socket.on("close", () => this.fail("Unity 已断开。"));
    socket.on("data", (chunk: string) => {
      if (this.closed) return;
      buffer += chunk;
      let end: number;
      while (!this.closed && (end = buffer.indexOf("\n")) >= 0) {
        const line = buffer.slice(0, end);
        buffer = buffer.slice(end + 1);
        if (Buffer.byteLength(line) > maxReplyBytes) return this.fail("Unity 返回了过大的消息。");
        try {
          const reply = avatarReplySchema.parse(JSON.parse(line));
          if (!this.accepted) {
            if (reply.type !== "hello" || reply.protocol !== AVATAR_PROTOCOL ||
                reply.connectionId !== this.source.processInstanceId)
              return this.fail("Unity 控制协议或进程标识不匹配，请检查 Player 版本。");
            this.accepted = true;
            continue;
          }
          if (reply.type === "hello") return this.fail("Unity 重复握手。");
          this.options.receive(reply);
        } catch (error) {
          diagnostic("error", "unity.invalid-message", {}, error, this.source);
          return this.fail("Unity 控制消息无效。");
        }
      }
      if (Buffer.byteLength(buffer) > maxReplyBytes) this.fail("Unity 返回了过大的消息。");
    });
  }

  get connected() { return this.accepted && !this.closed; }
  get writableNeedDrain() { return this.channel?.writableNeedDrain ?? true; }
  get writable() { return this.connected && !!this.channel?.writable; }
  get destroyed() { return this.closed || !!this.channel?.destroyed; }

  send(message: object, done?: (error?: Error | null) => void): void {
    const socket = this.channel;
    if (!this.connected || !socket?.writable || socket.writableLength > maxWriteQueue) {
      const error = new Error("Unity 控制通道不可用或拥塞。");
      done?.(error);
      this.fail(error.message);
      return;
    }
    socket.write(JSON.stringify({ epoch: this.epoch, ...message }) + "\n", done);
  }

  private fail(message: string) {
    if (this.closed) return;
    this.close();
    this.options.failure(message);
  }

  close() {
    if (this.closed) return;
    this.closed = true;
    this.channel?.destroy();
    this.server.close();
    this.child?.kill();
  }
}

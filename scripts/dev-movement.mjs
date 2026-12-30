import { randomUUID } from "node:crypto";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { existsSync, rmSync } from "node:fs";
import { mkdir, mkdtemp, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { createServer } from "node:net";
import { dirname, join, resolve } from "node:path";
import { createInterface } from "node:readline";
import { loadNativeCharacter, loadPrefabCharacter } from "./native-character.mjs";
import { loadDefaultRuntimePackage } from "./load-default-package.mjs";
import { characterArchiveExtension, checkInput, previewControls } from "./check-character.mjs";

const player = resolve(process.env.KATARUNE_AVATAR_PLAYER ?? "unity/KataruneAvatar/Builds/Windows-v1/KataruneAvatar.exe");
const checking = process.argv[2] === "--check";
const archive = characterArchiveExtension.test(process.argv[2] ?? "");
const output = resolve(checking ? ".test-dist/check-character" : ".test-dist/dev-movement");
await mkdir(output, { recursive: true });
const stage = checking || archive ? await mkdtemp(join(tmpdir(), "katarune-check-")) : output;
if (checking || archive) process.once("exit", () => rmSync(stage, { recursive: true, force: true, maxRetries: 3 }));
const file = join(stage, "package.json");
const runtime = checking
  ? await checkInput(process.argv.slice(3), stage)
  : archive
  ? await checkInput([process.argv[2]], stage)
  : process.argv[2]?.startsWith("prefab:")
  ? await loadPrefabCharacter(process.argv[2].slice(7))
  : process.argv[2]
  ? await loadNativeCharacter(process.argv[2])
  : (await loadDefaultRuntimePackage(resolve("resources/characters/default-package"))).runtime;
const options = process.argv.slice(checking ? 4 : 3);
const kaze = options.includes("--kaze");
const actions = options.filter(value => value !== "--kaze");
if (actions.length > 1) throw new Error("只能预览一个动作。");
const key = actions[0];
if (key === "list") {
  console.table(runtime.actions.map(({ key, playback }) => ({ key, kind: playback.kind })));
  process.exit(0);
}
const preview = key && runtime.actions.find(action => action.key === key);
if (key && !preview) throw new Error("人物包缺少 " + key + "，用 list 查看已打包动作。");
if (!existsSync(player)) throw new Error("找不到 Unity Player，请先运行 npm run build:avatar:dev");
await writeFile(file, JSON.stringify(runtime));

const pipe = "katarune-movement-" + randomUUID();
const server = createServer();
server.listen("\\\\.\\pipe\\" + pipe);
await once(server, "listening");
const connection = once(server, "connection");
const child = spawn(player, [
  "-force-d3d11", "-force-d3d11-bitblt-model",
  ...(checking ? ["-screen-fullscreen", "0", "-screen-width", "900", "-screen-height", "720"]
    : ["-screen-fullscreen", "1", "-window-mode", "borderless"]),
  ...(kaze ? ["--kaze"] : []),
  ...(preview ? ["--action", preview.id] : []),
  "-logFile", join(output, "player.log"), "--exit-on-error",
], {
  cwd: dirname(player), stdio: "ignore",
  env: { ...process.env, KATARUNE_AVATAR_PIPE: pipe, KATARUNE_CHARACTER_PACKAGE: file },
});
let active = false, controls;
const log = join(output, "player.log");
const timeout = setTimeout(() => {
  console.error("启动超时，请检查", log);
  child.kill();
}, 45000);
const stop = () => child.kill();
process.once("SIGINT", stop);
const closed = once(child, "close");
try {
  const connected = await Promise.race([connection, closed.then(() => null)]);
  if (!connected) throw new Error("Player 启动失败，请检查 " + log);
  const [socket] = connected;
  server.close();
  const send = message => socket.write(JSON.stringify(message) + "\n");
  const requestId = randomUUID();
  let selected = false;
  for await (const line of createInterface({ input: socket })) {
    const message = JSON.parse(line);
    if (checking) {
      if (message.type === "ready" && !active) {
        clearTimeout(timeout);
        active = true;
        controls = previewControls(message.capabilities, runtime.grants, send, stop, stage);
      }
      controls?.receive(message);
    } else if (message.type === "ready" && preview) {
      // Keep the motor disabled so it cannot replace a single-clip preview with input.
      send({ type: "window-layout", value: JSON.stringify({
        requestId, mode: "immersive", cameraView: "fullbody", applyGeometry: false, adjusting: false,
      }) });
    } else if (message.type === "ready") {
      send({ id: randomUUID(), operation: "background", value: "movement-range" });
    } else if (!selected && message.type === "presentation" && message.backgroundId === "movement-range") {
      selected = true;
      send({ type: "window-layout", value: JSON.stringify({
        requestId, mode: "immersive", cameraView: "center", applyGeometry: false, adjusting: true,
      }) });
    } else if (message.type === "window-state") {
      if (message.requestId === requestId && message.mode === "immersive" && message.adjusting === !preview) {
        clearTimeout(timeout);
        active = true;
        if (kaze) console.log("已请求 kaze-mio 渲染基准模式。");
        if (preview) console.log("预览 " + key + "，按 Ctrl+C 退出。");
        else console.log("移动测试场已就绪。WASD 移动，Shift 突进，Ctrl 慢走，Space 跳跃，Esc 退出。");
      } else if (active && !preview && !message.adjusting) break;
    }
  }
  if (!active) throw new Error("Player 未就绪，请检查 " + log);
} finally {
  controls?.close();
  clearTimeout(timeout);
  if (server.listening) server.close();
  if (child.exitCode === null) child.kill();
  await closed;
}

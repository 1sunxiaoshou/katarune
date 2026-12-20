import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { createServer } from "node:net";
import { spawn, execFile } from "node:child_process";
import { promisify } from "node:util";
import { mkdir, stat, writeFile, readFile } from "node:fs/promises";
import { resolve, join, dirname } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { loadDefaultRuntimePackage } from "./runtimePackage.mjs";

// Real visible Player, default local model; no provider calls or personal data.
const executable = resolve(process.env.KATARUNE_AVATAR_PLAYER ?? "unity/KataruneAvatar/Builds/Windows/KataruneAvatar.exe");
const output = resolve(process.env.KATARUNE_IMMERSIVE_OUTPUT ?? ".test-dist/immersive-player");
const backgroundOverride = process.env.KATARUNE_TEST_BACKGROUND;
assert.ok(!backgroundOverride || ["film", "cloud-observatory", "apricot-room", "movement-range"].includes(backgroundOverride));
await mkdir(output, { recursive: true });
const packageRoot = resolve("resources/characters/default-package");
const packageFile = join(output, "package.json");
const { runtime: pack } = process.env.KATARUNE_ORIGINAL_OUTPUT
  ? await (await import("../scripts/build-original.mjs")).originalPackage(process.env.KATARUNE_ORIGINAL_OUTPUT)
  : await loadDefaultRuntimePackage(packageRoot);
await writeFile(packageFile, JSON.stringify(pack));
const native = async (processId = 0) => JSON.parse((await promisify(execFile)("pwsh", [
  "-NoProfile", "-File", resolve("tests/native-avatar-window.ps1"), "-AvatarProcessId", String(processId),
], { windowsHide: true, timeout: 10_000 })).stdout);
const rect = await native();
const results = [];
for (const cameraView of ["fullbody", "center", "closeup", "overhead", "side"]) {
  const pipe = `katarune-immersive-test-${randomUUID()}`;
  const capture = join(output, `${cameraView}.png`);
  const log = join(output, `${cameraView}.log`);
  let socket, child, failure;
  const messages = [];
  const server = createServer(connection => {
    socket = connection;
    connection.setEncoding("utf8");
    let buffer = "";
    connection.on("data", chunk => {
      buffer += chunk;
      let end;
      while ((end = buffer.indexOf("\n")) >= 0) {
        messages.push(JSON.parse(buffer.slice(0, end)));
        buffer = buffer.slice(end + 1);
      }
    });
  });
  const until = async (condition, description) => {
    const deadline = Date.now() + 30_000;
    while (!await condition()) {
      if (failure) throw failure;
      assert.ok(Date.now() < deadline, description);
      await delay(30);
    }
  };
  try {
    await new Promise(resolve => server.listen(`\\\\.\\pipe\\${pipe}`, resolve));
    const started = Date.now();
    child = spawn(executable, ["-force-d3d11", "-force-d3d11-bitblt-model", "-screen-fullscreen", "1",
      "-window-mode", "borderless", "-logFile", log, "--screenshot", capture, "--capture-delay", "5", "--exit-on-error"], {
      cwd: dirname(executable), windowsHide: true, stdio: "ignore",
      env: { ...process.env, KATARUNE_AVATAR_PIPE: pipe, KATARUNE_CHARACTER_PACKAGE: packageFile },
    });
    child.on("error", error => { failure = error; });
    child.on("exit", code => { failure = new Error(`Player exited early: ${code}`); });
    await until(() => messages.some(m => m.type === "ready"), "Player did not become ready");
    const layout = async (mode, view = cameraView, applyGeometry = false, adjusting = false) => {
      const requestId = randomUUID();
      socket.write(JSON.stringify({ type: "window-layout", value: JSON.stringify({
        requestId, mode, cameraView: view, applyGeometry, rect, adjusting,
        x: .78, y: .5, height: .65, yaw: 18, pitch: 4,
      }) }) + "\n");
      await until(() => messages.some(m => m.type === "window-state" && m.requestId === requestId), "Layout acknowledgement missing");
      return messages.find(m => m.type === "window-state" && m.requestId === requestId);
    };
    const desktop = await layout("desktop", cameraView, true);
    if (backgroundOverride || cameraView === "center") {
      const backgroundId = backgroundOverride ?? "cloud-observatory";
      const requestId = randomUUID();
      socket.write(JSON.stringify({ id: requestId, operation: "background", value: backgroundId }) + "\n");
      await until(() => messages.some(m => m.type === "presentation" && m.backgroundId === backgroundId), "Background selection missing");
    }
    const entered = await layout("immersive");
    assert.equal(entered.mode, "immersive");
    assert.equal(entered.cameraView, cameraView);
    if (["apricot-room", "movement-range"].includes(backgroundOverride) && cameraView === "center") {
      const controlling = await layout("immersive", cameraView, false, true);
      assert.equal(controlling.adjusting, true);
      const move = async (key, input) => {
        const action = pack.actions.find(a => a.key === key);
        assert.ok(action, `Default package is missing ${key}`);
        const first = messages.length;
        socket.write(JSON.stringify({ type: "window-move-input", value: JSON.stringify({
          x: 0, z: 0, sprint: false, walkHeld: false, walkToggleSeq: 0, jumpSeq: 0, ...input,
        }) }) + "\n");
        await until(() => messages.slice(first).some(m => m.type === "presentation" && m.action === action.id),
          `Controller did not enter ${key}`);
      };
      await move("run", { z: 1 });
      await move("sprint", { x: 1, sprint: true });
      await move("walk", { x: -1, walkHeld: true });
      await move("jump-walk", { jumpSeq: 1 });
      const exitedControl = await layout("immersive", cameraView, false, false);
      assert.equal(exitedControl.mode, "immersive");
      assert.equal(exitedControl.adjusting, false);
    }
    if (["apricot-room", "movement-range"].includes(backgroundOverride) && cameraView === "fullbody") {
      const walk = pack.actions.find(action => action.key === pack.body?.walk?.action);
      assert.ok(walk, "The default body must expose its calibrated walk");
      const id = randomUUID();
      socket.write(JSON.stringify({ id, operation: "desktop-action", value: walk.id }) + "\n");
      await until(() => messages.some(m => m.type === "result" && m.id === id), "Walk command timed out");
      const result = messages.find(m => m.type === "result" && m.id === id);
      assert.equal(result.ok, true, result.error);
    }
    await delay(1200);
    const immersiveWindow = await native(child.pid);
    assert.equal(immersiveWindow.topmost, false);
    assert.equal(immersiveWindow.toolWindow, false);
    assert.equal(immersiveWindow.appWindow, true);
    assert.equal(immersiveWindow.clickThrough, false);
    for (const field of ["x", "y", "width", "height"]) assert.equal(immersiveWindow[field], rect[field]);
    await until(async () => (await stat(capture).catch(() => null))?.mtimeMs > started, "Player screenshot missing");
    assert.ok((await stat(capture)).size > 20_000);
    const restored = await layout("desktop");
    await delay(1100);
    const desktopWindow = await native(child.pid);
    assert.equal(desktopWindow.topmost, true);
    assert.equal(desktopWindow.toolWindow, true);
    assert.equal(desktopWindow.appWindow, false);
    assert.equal(desktopWindow.clickThrough, true);
    for (const field of ["x", "y", "height", "yaw", "pitch"]) assert.equal(restored[field], desktop[field]);
    const playerLog = await readFile(log, "utf8");
    assert.doesNotMatch(playerLog, /Shader error|NullReferenceException|ArgumentException/);
    results.push({ cameraView, immersiveWindow, desktopWindow, restored: true });
  } finally {
    socket?.destroy();
    server.close();
    if (child && child.exitCode === null) {
      const exited = new Promise(resolve => child.once("exit", resolve));
      child.kill();
      await exited;
    }
  }
}
await writeFile(join(output, "result.json"), JSON.stringify(results, null, 2));
console.log("[immersive] Five real Player presets, native window policies, screenshots and desktop restoration passed.");

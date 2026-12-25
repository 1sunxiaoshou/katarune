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
const executable = resolve(process.env.KATARUNE_AVATAR_PLAYER ?? "unity/KataruneAvatar/Builds/Windows-v1/KataruneAvatar.exe");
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
  const world = ["apricot-room", "movement-range"].includes(backgroundOverride);
  const checkControls = world && cameraView === "center";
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
      env: { ...process.env, KATARUNE_AVATAR_PIPE: pipe, KATARUNE_CHARACTER_PACKAGE: packageFile,
        ...(checkControls && { KATARUNE_SPEECH_CAPTURE: output, KATARUNE_CAPTURE_POSE_ONLY: "1", KATARUNE_CAPTURE_FPS: "60" }) },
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
    const scene = () => messages.findLast(m => m.type === "presentation")?.sceneType;
    await until(() => scene() === "stage", "Desktop should stay on stage even with a world selected");
    const requestPerformance = async () => {
      const id = randomUUID();
      const value = JSON.stringify({ steps: [{ at: "start", expression: pack.grants.expressions[0] }] });
      socket.write(JSON.stringify({ id, operation: "performance", value, toolCallId: id }) + "\n");
      const result = () => messages.find(m => m.type === "result" && m.id === id);
      await until(result, "Performance acknowledgement missing");
      return result();
    };
    // Leave an approved AI command waiting for its stream marker during the switch.
    const queued = checkControls ? await requestPerformance() : null;
    if (queued) assert.equal(queued.ok, true, queued.error);
    const entered = await layout("immersive");
    await until(() => scene() === (world ? "world" : "stage"), "Immersive scene type missing");
    assert.equal(entered.mode, "immersive");
    assert.equal(entered.cameraView, cameraView);
    if (queued) {
      await until(() => messages.some(m => m.type === "performance" &&
        m.performance.performanceId === queued.id && m.performance.state === "cancelled"),
        "Queued stage performance survived the switch to world");
      const denied = await requestPerformance();
      assert.equal(denied.ok, false);
      assert.match(denied.error, /手动/);
      const controlling = await layout("immersive", cameraView, false, true);
      assert.equal(controlling.adjusting, true);
      // Ground locomotion and airborne transitions run independently of the package action lane.
      const frames = async () => (await readFile(join(output, "frames.jsonl"), "utf8")).split("\n").slice(0, -1);
      const move = async (key, input) => {
        const action = pack.actions.find(a => a.key === key);
        assert.ok(action, `Default package is missing ${key}`);
        const first = (await frames()).length;
        socket.write(JSON.stringify({ type: "window-move-input", value: JSON.stringify({
          x: 0, z: 0, sprint: false, walkHeld: false, walkToggleSeq: 0, jumpSeq: 0, ...input,
        }) }) + "\n");
        await until(async () => (await frames()).slice(first).some(line => {
          const frame = JSON.parse(line);
          return frame.worldMovementKey === key || frame.actionId === action.id;
        }),
          `Controller did not enter ${key}`);
      };
      if (backgroundOverride === "movement-range") {
        const speechId = randomUUID();
        const speech = join(output, "handoff.wav");
        const rate = 24000, wav = Buffer.alloc(44 + rate * 2 * 20);
        wav.write("RIFF"); wav.writeUInt32LE(wav.length - 8, 4); wav.write("WAVEfmt ", 8);
        wav.writeUInt32LE(16, 16); wav.writeUInt16LE(1, 20); wav.writeUInt16LE(1, 22);
        wav.writeUInt32LE(rate, 24); wav.writeUInt32LE(rate * 2, 28); wav.writeUInt16LE(2, 32);
        wav.writeUInt16LE(16, 34); wav.write("data", 36); wav.writeUInt32LE(wav.length - 44, 40);
        await writeFile(speech, wav);
        socket.write(JSON.stringify({ id: speechId, operation: "speech", value: speech, text: "角色交接测试。", segments: [] }) + "\n");
        const speechState = status => messages.some(m => m.id === speechId && m.status === status);
        await until(() => speechState("started"), "Speech must start before preparing the next character");
        await move("walk", { z: 1, walkHeld: true });
        const select = async (operation, value, selectionId = randomUUID()) => {
          const id = randomUUID();
          socket.write(JSON.stringify({ operation, value, selectionId, id }) + "\n");
          await until(() => messages.some(m => m.id === id), operation + " timed out");
          return messages.find(m => m.id === id);
        };
        const active = await select("query-selection", "active");
        const failed = await select("prepare-package", JSON.stringify({ ...pack, model: join(output, "absent.vrm") }));
        assert.equal(failed.ok, false);
        assert.equal((await select("query-selection", "active")).instanceId, active.instanceId);
        const first = (await frames()).length;
        const candidate = await select("prepare-package", JSON.stringify({ ...pack, id: randomUUID() }));
        assert.equal(candidate.state, "prepared", candidate.error);
        const moving = (await frames()).slice(first).map(line => JSON.parse(line))
          .filter(frame => frame.playbackId === speechId && frame.worldMovementKey === "walk");
        assert.ok(moving.length > 1 && moving.at(-1).position > moving[0].position,
          "Walking and speech must progress while the next model loads");
        assert.ok(!speechState("cancelled") && !speechState("completed"));
        const committed = await select("commit-package", "2", candidate.selectionId);
        assert.equal(committed.instanceId, candidate.instanceId);
        await until(() => speechState("cancelled"), "Retiring the old avatar must end its speech");
        assert.equal(scene(), "world");
        console.log("[immersive] walking and speech continued until the new instance committed");
      }
      await move("run", { z: 1 });
      await move("sprint", { x: 1, sprint: true });
      await move("walk", { x: -1, walkHeld: true });
      await move("jump-walk", { x: -1, walkHeld: true, jumpSeq: 1 });
      const exitedControl = await layout("immersive", cameraView, false, false);
      assert.equal(exitedControl.mode, "immersive");
      assert.equal(exitedControl.adjusting, false);
    }
    if (world && cameraView === "fullbody") {
      const walk = pack.actions.find(action => action.key === pack.body?.walk?.action);
      assert.ok(walk, "The default body must expose its calibrated walk");
      const id = randomUUID();
      socket.write(JSON.stringify({ id, operation: "desktop-action", value: walk.id }) + "\n");
      await until(() => messages.some(m => m.type === "result" && m.id === id), "Walk command timed out");
      const result = messages.find(m => m.type === "result" && m.id === id);
      assert.ok(pack.programActionIds.includes(walk.id));
      assert.equal(result.ok, false, "Locomotion belongs to the movement controller");
      const gesture = pack.actions.find(action => action.key === "greet" && pack.grants.actions.includes(action.key));
      assert.ok(gesture);
      const manualId = randomUUID();
      socket.write(JSON.stringify({ id: manualId, operation: "desktop-action", value: gesture.id }) + "\n");
      await until(() => messages.some(m => m.type === "result" && m.id === manualId), "Gesture command timed out");
      const manual = messages.find(m => m.type === "result" && m.id === manualId);
      assert.equal(manual.ok, true, manual.error);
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
    await until(() => scene() === "stage", "Leaving immersive should restore stage control");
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

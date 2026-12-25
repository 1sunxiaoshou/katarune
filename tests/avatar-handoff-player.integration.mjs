import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { createServer } from "node:net";
import { once } from "node:events";
import { spawn, execFile } from "node:child_process";
import { mkdir, readFile, writeFile } from "node:fs/promises";
import { createInterface } from "node:readline";
import { dirname, join, resolve } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { promisify } from "node:util";
import { loadDefaultRuntimePackage } from "./runtimePackage.mjs";

const executable = resolve(process.env.KATARUNE_AVATAR_PLAYER ?? "unity/KataruneAvatar/Builds/Windows-v1/KataruneAvatar.exe");
const output = resolve(process.env.KATARUNE_AVATAR_TEST_OUTPUT ?? ".test-dist/avatar-handoff", String(Date.now()));
await mkdir(output, { recursive: true });
const { runtime } = await loadDefaultRuntimePackage(resolve("resources/characters/default-package"));
if (process.argv.includes("--prefab")) {
  runtime.model = resolve(".test-dist/character-prefabs/default.prefab.bundle");
  runtime.prefab = true;
}
if (process.argv.includes("--shared-vrma")) {
  const root = resolve("resources/shared-actions");
  const { actions } = JSON.parse(await readFile(join(root, "manifest.json"), "utf8"));
  for (const action of actions) {
    // Exercise motion reuse independently of the dance soundtrack and camera.
    const playback = { kind: "performance", motion: join(root, action.playback.motion) };
    runtime.actions.push({ ...action, id: randomUUID(), playback });
    runtime.grants.actions.push(action.key);
  }
}
const file = join(output, "package.json");
await writeFile(file, JSON.stringify(runtime));
const connectionId = randomUUID();
const pipe = "avatar-test-" + randomUUID();
const server = createServer();
const messages = [];
let socket, child, epoch = 1;
const send = message => socket.write(JSON.stringify({ epoch, ...message }) + "\n");
const wait = async (match, start = 0) => {
  const until = performance.now() + 60000;
  while (performance.now() < until) {
    const message = messages.slice(start).find(match);
    if (message) return message;
    assert.ok(child.exitCode === null && !socket.destroyed, "Player disconnected unexpectedly");
    await delay(10);
  }
  throw new Error("Timeout waiting for " + match + " after " + messages.slice(-5).map(m => m.type));
};
const request = async (operation, value, extra = {}) => {
  const id = randomUUID();
  send({ id, operation, value, ...extra });
  return wait(m => m.id === id && (m.type === "result" || m.type === "selection"));
};
const prepare = (pack, selectionId = randomUUID()) =>
  request("prepare-package", JSON.stringify(pack), { selectionId });
const query = () => request("query-selection", "actual");
const memory = async () => {
  const { stdout } = await promisify(execFile)("pwsh", ["-NoProfile", "-Command",
    "Get-Process -Id " + child.pid + " | Select-Object WorkingSet64,PeakWorkingSet64,PrivateMemorySize64 | ConvertTo-Json -Compress",
  ], { windowsHide: true });
  return JSON.parse(stdout);
};
try {
  server.listen("\\\\.\\pipe\\" + pipe);
  await once(server, "listening");
  const connected = once(server, "connection", { signal: AbortSignal.timeout(60000) });
  const start = performance.now();
  child = spawn(executable, ["--opaque-window", "-screen-fullscreen", "0", "-screen-width", "800", "-screen-height", "720",
    "-logFile", join(output, "player.log")], {
    cwd: dirname(executable), windowsHide: true, stdio: "ignore",
    env: { ...process.env, KATARUNE_SPEECH_CAPTURE: output, KATARUNE_CAPTURE_POSE_ONLY: "1", KATARUNE_CHARACTER_PACKAGE: file, KATARUNE_AVATAR_PIPE: pipe, KATARUNE_AVATAR_CONNECTION: connectionId },
  });
  [socket] = await connected;
  createInterface({ input: socket }).on("line", line => messages.push(JSON.parse(line)));
  const ready = await wait(m => m.type === "ready" || m.type === "startup-error");
  assert.deepEqual(messages[0], { type: "hello", protocol: 1, connectionId });
  assert.equal(ready.type, "ready", ready.error);
  const coldStartMs = Math.round(performance.now() - start);
  send({ type: "binding" });
  const firstQuery = await query();
  assert.equal(firstQuery.instanceId, ready.instanceId);
  assert.equal((await request("desktop-affect", "happy")).ok, true);
  await wait(m => m.type === "presentation" && m.affect === "happy");
  assert.equal((await request("bind-thread", String(epoch + 1))).ok, true);
  epoch++;
  assert.equal((await query()).instanceId, ready.instanceId);
  assert.equal((await request("desktop-affect", "neutral", { epoch: epoch - 1 })).ok, false);
  assert.equal((await prepare({ ...runtime, model: join(output, "absent.vrm") })).ok, false);
  const stale = await prepare({ ...runtime, id: randomUUID() });
  assert.equal(stale.state, "prepared", stale.error);
  assert.equal((await query()).instanceId, ready.instanceId);
  send({ operation: "cancel-prepare", selectionId: stale.selectionId });
  assert.equal((await request("commit-package", String(epoch + 1), { selectionId: stale.selectionId })).ok, false);
  assert.equal((await query()).instanceId, ready.instanceId);
  assert.equal(messages.filter(m => m.type === "ready").length, 1, "preparation must stay private");
  assert.equal(messages.filter(m => m.type === "presentation").at(-1).affect, "happy");
  const sample = { coldStartMs, before: await memory(), changes: [] };
  const other = { ...runtime, id: randomUUID(), version: "2.0.0" };
  if (process.argv.includes("--mixed")) {
    other.model = resolve(".test-dist/character-prefabs/default.prefab.bundle");
    other.prefab = true;
  }
  let active = ready.instanceId;
  const count = Number(process.env.KATARUNE_SWITCH_COUNT ?? 6);
  for (let index = 0; index < count; index++) {
    const target = index % 2 === 0 ? other : runtime;
    const started = performance.now();
    const candidate = await prepare(target);
    assert.equal(candidate.state, "prepared", candidate.error);
    assert.notEqual(candidate.instanceId, active);
    const prepared = performance.now();
    const { selectionId } = candidate;
    const change = await request("commit-package", String(epoch + 1), { selectionId });
    assert.equal(change.state, "committed", change.error);
    epoch++;
    const committed = performance.now();
    const current = await query();
    assert.equal(current.selectionId, selectionId);
    assert.equal(current.instanceId, candidate.instanceId);
    assert.equal(current.packageId, target.id);
    assert.equal(current.version, target.version);
    // Simulate an uncertain acknowledgement and a repeated commit.
    const duplicate = await request("commit-package", String(epoch), { selectionId });
    assert.equal(duplicate.instanceId, current.instanceId);
    if (index === 0) {
      const offset = messages.length;
      send({ id: firstQuery.id, operation: "query-selection", value: "actual" });
      const replayed = await wait(m => m.id === firstQuery.id, offset);
      assert.equal(replayed.instanceId, ready.instanceId, "Duplicate requests must replay the first result");
      assert.equal((await query()).instanceId, current.instanceId);
    }
    active = current.instanceId;
    await delay(450);
    sample.changes.push({ prepareMs: Math.round(prepared - started), commitMs: Math.round(committed - prepared), ...await memory() });
  }
  await delay(2000);
  sample.after = await memory();
  const frames = (await readFile(join(output, "frames.jsonl"), "utf8")).split("\n").slice(0, -1).map(line => JSON.parse(line));
  assert.ok(frames.length > count);
  for (const clock of ["time", "realtime"]) {
    if (frames[0][clock] === undefined) continue;
    const gaps = frames.slice(1).map((frame, index) => 1000 * (frame[clock] - frames[index][clock]));
    sample[clock] = { maxGapMs: Math.round(Math.max(...gaps)), over50ms: gaps.filter(ms => ms > 50).length };
  }
  await writeFile(join(output, "metrics.json"), JSON.stringify(sample, null, 2));
  console.log(JSON.stringify(sample));
  const closed = once(child, "exit", { signal: AbortSignal.timeout(15000) });
  if (process.argv.includes("--slow-reader")) {
    // Keep writing but stop reading. A saturated result queue must close the
    // managed Player rather than blocking Update or losing replies silently.
    socket.pause();
    socket.on("error", error => {
      if (error.code !== "EPIPE" && error.code !== "ECONNRESET") throw error;
    });
    for (let i = 0; i < 640; i++) send({ id: randomUUID(), operation: "query-selection", value: "actual" });
  } else socket.end();
  const [code] = await closed;
  assert.equal(code, 0);
  console.log("Managed handshake, active controls, failed/cancelled preparation, thread rebind, repeated commit, state query and disconnect passed.");
} finally {
  socket?.destroy();
  if (child?.exitCode === null) child.kill();
  server.close();
}

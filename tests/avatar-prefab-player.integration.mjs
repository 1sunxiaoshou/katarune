import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { randomUUID } from "node:crypto";
import { once } from "node:events";
import { access, mkdir, readFile, writeFile } from "node:fs/promises";
import { createServer } from "node:net";
import { dirname, join, resolve } from "node:path";
import { createInterface } from "node:readline";
import { setTimeout as delay } from "node:timers/promises";
import { loadPrefabCharacter } from "../scripts/native-character.mjs";
import { loadDefaultRuntimePackage } from "./runtimePackage.mjs";

// Real package protocol, real motion assets and final mesh weights, no providers.
const player = resolve(process.env.KATARUNE_AVATAR_PLAYER ?? "unity/KataruneAvatar/Builds/Windows/KataruneAvatar.exe");
const output = resolve(".test-dist/prefab-player");
const startup = join(output, "startup.json");
const log = join(output, "player.log");
const compiled = await loadPrefabCharacter("default");
const nativeId = process.argv[2] ?? "klee";
const native = await loadPrefabCharacter(nativeId);
assert.notEqual(native.model, compiled.model);
const { runtime: legacy } = await loadDefaultRuntimePackage(resolve("resources/characters/default-package"));
await Promise.all([player, compiled.model, native.model].map(file => access(file)));
await mkdir(output, { recursive: true });
await writeFile(startup, JSON.stringify(compiled));

const pipe = "katarune-prefab-" + randomUUID();
const server = createServer();
const messages = [];
let socket, child, failure;
server.on("connection", connection => {
  socket = connection;
  connection.on("error", error => { failure = error; });
  createInterface({ input: connection }).on("line", line => messages.push(JSON.parse(line)));
});
async function wait(predicate, from = 0) {
  const deadline = Date.now() + 60000;
  while (Date.now() < deadline) {
    if (failure) throw failure;
    const found = messages.slice(from).find(predicate);
    if (found) return found;
    await delay(25);
  }
  throw new Error("Player timed out, check .test-dist/prefab-player/player.log");
}
function send(request) {
  socket.write(JSON.stringify(request) + "\n");
}
async function request(operation, value, ok = true) {
  const id = randomUUID();
  if (operation === "expression") {
    send({ type: "event", runId: "prefab-test", event: {
      type: "tool-input-available", toolName: "set_expression", toolCallId: id, input: {},
    } });
  }
  send({ operation, value, id, toolCallId: id, allowSpeech: true });
  const reply = await wait(m => m.type === "result" && m.id === id);
  assert.equal(reply.ok, ok, operation + ": " + (reply.error || "unexpected result"));
}
async function ready(pkg, from) {
  const { capabilities } = await wait(m => m.type === "ready" &&
    m.capabilities.actions.some(a => a.id === pkg.actions[0].id), from);
  assert.deepEqual(capabilities.actions.map(a => a.id).sort(), pkg.actions.map(a => a.id).sort());
  if (pkg !== native || nativeId === "klee") assert.ok(capabilities.expressions.includes("happy"));
}
async function load(pkg) {
  const start = messages.length;
  await request("load-package", JSON.stringify(pkg));
  await ready(pkg, start);
}
async function frames() {
  const data = await readFile(join(output, "frames.jsonl"), "utf8");
  return data.split("\n").slice(0, -1).map(JSON.parse);
}
async function walk(pkg) {
  const id = pkg.actions.find(a => a.key === "walk").id;
  const start = (await frames()).length;
  await request("desktop-action", id);
  await delay(1600);
  const samples = (await frames()).slice(start).filter(f => f.actionId === id && f.modelPath === pkg.model);
  assert.ok(samples.length >= 4, "expected walk frames for " + pkg.id);
  const images = await Promise.all([samples[0], samples.at(-1)].map(f => readFile(join(output, f.file))));
  assert.ok(!images[0].equals(images[1]), "camera images must change during the walk");
  const first = samples[0].legRotation;
  assert.ok(samples.some(({ legRotation: q }) =>
    Math.abs(q.x*first.x + q.y*first.y + q.z*first.z + q.w*first.w) < Math.cos(5 * Math.PI / 360)),
    "walk must rotate the leg by more than five degrees");
  await request("desktop-action", "none");
  console.log(pkg.id, "walk frames:", samples.length);
}

try {
  server.listen("\\\\.\\pipe\\" + pipe);
  await once(server, "listening");
  child = spawn(player, ["--opaque-window", "-screen-fullscreen", "0", "-screen-width", "640",
    "-screen-height", "640", "-logFile", log], {
    cwd: dirname(player), windowsHide: true, stdio: "ignore",
    env: { ...process.env, KATARUNE_CHARACTER_PACKAGE: startup, KATARUNE_AVATAR_PIPE: pipe,
      KATARUNE_SPEECH_CAPTURE: output, KATARUNE_CAPTURE_FPS: "10", KATARUNE_CAPTURE_CAMERA: "1" },
  });
  child.on("error", error => { failure = error; });
  child.on("exit", code => { failure = new Error("Player exited " + code); });
  await ready(compiled, 0);
  send({ type: "binding", epoch: 1 });
  await delay(800);
  await request("expression", "happy");
  await delay(1400);
  assert.ok((await frames()).some(f => f.happy > 0.1 && f.morphs.some(m => m.name === "笑い" && m.weight > 0.1)),
    "expected a smile on the compiled VRM mesh");
  await walk(compiled);
  await request("validate-package", JSON.stringify(compiled));
  await load(native);
  if (nativeId === "klee") {
    await request("expression", "happy");
    await delay(1400);
    assert.ok((await frames()).some(f => f.modelPath === native.model && f.happy > 0.1 &&
      ["Mouth_Smile01", "Brow_Smily_L"].every(name => f.morphs.some(m => m.name === name && m.weight > 0.1))),
      "expected the native sample smile on both mouth and brow meshes");
  }
  await request("load-package", JSON.stringify({ ...native, body: { ...native.body, height: 0 } }), false);
  await walk(native);
  await Promise.all([request("load-package", JSON.stringify(compiled), false), load(native)]);
  await load(compiled);
  await walk(compiled);
  await load(legacy);
  await load(native);
  await walk(native);
  await delay(400);
  assert.doesNotMatch(await readFile(log, "utf8"), /(?:NullReference|MissingReference|InvalidOperation|ObjectDisposed)Exception|A Native Collection has not been disposed/);
  console.log("Prefab player: expression, locomotion, replacement, rollback, cancellation and legacy VRM passed.");
} finally {
  socket?.destroy();
  server.close();
  if (child && child.exitCode === null) child.kill();
}

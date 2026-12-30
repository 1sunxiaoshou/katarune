import assert from "node:assert/strict";
import { defaultAvatarVideo } from "../src/shared/avatarVideo.ts";
import { spawn } from "node:child_process";
import { randomUUID } from "node:crypto";
import { once } from "node:events";
import { access, mkdir, readFile, writeFile } from "node:fs/promises";
import { createServer } from "node:net";
import { dirname, join, resolve } from "node:path";
import { createInterface } from "node:readline";
import { setTimeout as delay } from "node:timers/promises";
import { originalPackage } from "../scripts/build-original.mjs";
import { writePackageVrmaFixture } from "./packageVrmaFixture.mjs";
import { loadDefaultRuntimePackage } from "./runtimePackage.mjs";

const player = resolve(process.env.KATARUNE_AVATAR_PLAYER ?? "unity/KataruneAvatar/Builds/Windows-v1/KataruneAvatar.exe");
const started = Date.now();
const output = resolve(process.env.KATARUNE_AVATAR_TEST_OUTPUT ?? ".test-dist", "original-player");
const startup = join(output, "startup.json");
const log = join(output, "player.log");
const original = process.env.KATARUNE_ORIGINAL_OUTPUT;
assert.ok(original, "Set KATARUNE_ORIGINAL_OUTPUT to the OriginalAvatarBuilder output directory");
const { library, runtime: compiled } = await originalPackage(original);
const { runtime: vrm } = await loadDefaultRuntimePackage(resolve("resources/characters/default-package"), library);
const video = process.env.KATARUNE_CAPTURE_1440P60 === "1";
async function observe(ms) {
  if (!video) return delay(ms);
  const end = (await frames()).length + Math.ceil(ms * 0.06);
  const timeout = Date.now() + 120000;
  while ((await frames()).length < end) {
    if (failure) throw failure;
    if (Date.now() >= timeout) throw new Error("Video capture timed out");
    await delay(80);
  }
}
await Promise.all([player, compiled.model, vrm.model].map(file => access(file)));
await mkdir(output, { recursive: true });
if (!video) {
  const motion = join(output, "shared.vrma");
  await writePackageVrmaFixture(vrm.model, motion, false, [
    { bone: "leftUpperLeg", axis: [1, 0, 0], amplitude: .5 },
  ]);
  compiled.actions.push({ id: randomUUID(), key: "shared-vrma", name: "共享动作", description: "VRMA 骨骼采样",
    playback: { kind: "performance", motion } });
}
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
  throw new Error("Player timed out, check " + log);
}
function send(request) {
  socket.write(JSON.stringify(request) + "\n");
}
async function request(operation, value, ok = true) {
  const id = randomUUID();
  send({ operation, value, id });
  const reply = await wait(m => m.type === "result" && m.id === id);
  assert.equal(reply.ok, ok, operation + ": " + (reply.error || "unexpected result"));
  return id;
}
async function ready(pkg, from) {
  const { capabilities } = await wait(m => m.type === "ready" &&
    m.capabilities.actions.some(a => a.id === pkg.actions[0].id), from);
  assert.deepEqual(capabilities.actions.map(a => a.id).sort(), pkg.actions.map(a => a.id).sort());
  assert.deepEqual(capabilities.expressions, ["neutral", ...pkg.expressions.map(e => e.key)]);
  return capabilities;
}
async function load(pkg) {
  const start = messages.length;
  await request("load-package", JSON.stringify(pkg));
  return ready(pkg, start);
}
let epoch = 1;
async function rebind(pkg) {
  await request("session-reset", String(++epoch));
  return load(pkg);
}
async function frames() {
  const data = await readFile(join(output, "frames.jsonl"), "utf8");
  return data.split("\n").slice(0, -1).map(JSON.parse);
}
async function untilFrame(from, predicate, description) {
  const deadline = Date.now() + 5000;
  while (Date.now() < deadline) {
    if (failure) throw failure;
    const found = (await frames()).slice(from).find(predicate);
    if (found) return found;
    await delay(40);
  }
  throw new Error("Missing frame: " + description);
}
try {
  server.listen("\\\\.\\pipe\\" + pipe);
  await once(server, "listening");
  child = spawn(player, ["--opaque-window", "-screen-fullscreen", "0", "-screen-width", video ? "1280" : "640",
    "-screen-height", video ? "720" : "640", "-logFile", log], {
    cwd: dirname(player), windowsHide: true, stdio: "ignore",
    env: { ...process.env, KATARUNE_CHARACTER_PACKAGE: startup, KATARUNE_AVATAR_PIPE: pipe,
      KATARUNE_SPEECH_CAPTURE: output, KATARUNE_CAPTURE_FPS: "10", KATARUNE_CAPTURE_CAMERA: "1" },
  });
  child.on("error", error => { failure = error; });
  child.on("exit", code => { failure = new Error("Player exited " + code); });
  await ready(compiled, 0);
  send({ type: "binding", epoch });
  await observe(4450);
  const idle = await frames();
  assert.ok(idle.length >= 8 && idle.at(-1).time - idle[0].time > 4, "observe two standby cycles");
  const apply = (overrides, ok = true) =>
    request("video-settings", JSON.stringify({ ...defaultAvatarVideo, ...overrides }), ok);
  if (!video) {
    const paired = idle[0].auxiliaryActions;
    const actions = new Set(compiled.actions.map(action => action.key));
    const profileActions = new Set((library.profiles.get(compiled.bodyType)?.actions ?? []).map(a => a.key));
    assert.equal(new Set(paired).size, paired.length);
    for (const track of paired) {
      const key = track.replace(/(?:\+Mirror|-enter|-exit)$/, "");
      assert.ok((actions.has(key) || profileActions.has(key)) && paired.includes(key), "Unpaired auxiliary track " + track);
    }
    for (const key of ["sprint-start", "sprint", "sprint-to-run", "run-to-walk", "sprint-stop-left"])
      assert.ok(paired.includes(key + "+Mirror"), "Missing authored mirror " + key);
    console.log("Paired actions", paired.length);
    await apply({ postProcessing: false });
    await untilFrame(idle.length, f => f.cameraHdr === false, "post processing off");
    await apply({ strength: 1.5 }, false);
    await apply({ postProcessing: "false" }, false);
    const afterDisable = (await frames()).length;
    await apply({});
    await untilFrame(afterDisable, f => f.cameraHdr, "post processing on");
    console.log("Post processing switch and invalid setting rejection passed");
  }
  const keys = ["walk", "run", "sprint-start", "sprint"];
  if (!video) keys.push("shared-vrma");
  for (const key of keys) {
    const action = compiled.actions.find(a => a.key === key);
    assert.ok(action, key);
    const start = (await frames()).length;
    await request("desktop-action", action.id);
    const playing = f => f.actionId === action.id && f.modelPath === compiled.model;
    const first = await untilFrame(start, playing, key);
    await observe(key === "walk" ? 2900 : 1600);
    const samples = (await frames()).slice(start).filter(playing);
    const r = first.legRotation;
    assert.ok(samples.some(({ legRotation: q }) =>
      Math.abs(q.x*r.x + q.y*r.y + q.z*r.z + q.w*r.w) < Math.cos(5 * Math.PI / 360)),
      key + " must rotate the visible leg");
    console.log(key, samples.length);
  }
  if (!video && process.env.KATARUNE_VERIFY_AUX === "1") {
    const extra = idle[0].auxiliaryActions.filter(key =>
      !key.endsWith("+Mirror") && !key.endsWith("-enter") && !key.endsWith("-exit") && key !== "idle" && !keys.includes(key));
    for (const key of extra) {
      const action = compiled.actions.find(a => a.key === key);
      if (!action) continue;
      const start = (await frames()).length;
      await request("desktop-action", action.id);
      await untilFrame(start, f => f.actionId === action.id && f.modelPath === compiled.model, key);
      await observe(160);
      await request("desktop-action", "none");
    }
    console.log("Additional paired action starts", extra.length);
  }
  console.log("Original frames", (await frames()).length);
  await rebind(vrm);
  if (video) {
    await observe(600);
  } else {
    await untilFrame((await frames()).length, f => f.modelPath === vrm.model && f.cameraHdr, "VRM inherits on");
    await apply({ postProcessing: false });
    await untilFrame((await frames()).length, f => f.modelPath === vrm.model && f.cameraHdr === false, "VRM off");
  }
  await rebind(compiled);
  if (!video) {
    await untilFrame((await frames()).length, f => f.modelPath === compiled.model && f.cameraHdr === false, "original inherits off");
    await apply({});
    await untilFrame((await frames()).length, f => f.cameraHdr, "camera back on");
    console.log("Camera post processing persisted across both package switches");
  }
  assert.match(await readFile(log, "utf8"), /AVATAR_HDR format=R16G16B16A16_SFloat msaa=MSAA4x/);
  console.log("Original Avatar, 5 motions and VRM round trip passed");
  assert.doesNotMatch(await readFile(log, "utf8"), /(?:NullReference|MissingReference|InvalidOperation|ObjectDisposed)Exception|A Native Collection has not been disposed/);
  console.log("Player test took", ((Date.now() - started) / 1000).toFixed(1), "s");
} finally {
  socket?.destroy();
  server.close();
  if (child && child.exitCode === null) child.kill();
}

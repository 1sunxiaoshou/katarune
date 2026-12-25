import { loadInteractionFixture } from "./runtimePackage.mjs";
import assert from "node:assert/strict";
import { createHash, randomUUID } from "node:crypto";
import { createServer } from "node:net";
import { spawn } from "node:child_process";
import { mkdir, readFile, writeFile } from "node:fs/promises";
import { dirname, resolve, join } from "node:path";
import { writePackageVrmaFixture } from "./packageVrmaFixture.mjs";

const output = resolve(process.env.KATARUNE_AVATAR_TEST_OUTPUT ?? ".test-dist/avatar-packages", String(Date.now()));
await mkdir(output, { recursive: true });
const executable = resolve(
  process.argv.slice(2).find(arg => !arg.startsWith("--")) ?? process.env.KATARUNE_AVATAR_PLAYER ?? "unity/KataruneAvatar/Builds/Windows-v1/KataruneAvatar.exe",
);
const withAudio = process.argv.includes("--audio");
const builtinRoot = resolve("resources/characters/default-package");
const angleBetween = (a, b) => 2 * Math.acos(Math.min(1, Math.abs(a.x*b.x + a.y*b.y + a.z*b.z + a.w*b.w))) * 180 / Math.PI;
const model = join(builtinRoot, "avatar/model.vrm");
const fixture = join(output, "fixture.vrma"),
  unsupported = join(output, "unsupported.vrma");
await writePackageVrmaFixture(model, fixture);
await writePackageVrmaFixture(model, unsupported, true);
const actionId = randomUUID(),
  nextActionId = randomUUID();
const base = {
  descriptorVersion: 1, id: "builtin:default", version: "1.0.0", model,
  idle: { variations: [] }, actions: [], bindings: [],
  expressions: [{ key: "happy", name: "开心", description: "问候", source: "happy" }],
  grants: { actions: [], expressions: ["happy"] },
};
const { runtime: builtin, actionIds: builtinIds } = await loadInteractionFixture(builtinRoot);
const resources = resolve(builtinRoot, "../..");
const nativeMotions = JSON.parse(await readFile(join(resources, "native-motions.json"), "utf8"));
async function nativeMotion(path) {
  const relative = path.slice(resources.length + 1).replaceAll("\\", "/");
  const metadata = nativeMotions.clips.find(clip => clip.file === relative);
  assert.ok(metadata, `Missing native provenance for ${relative}`);
  assert.equal(createHash("sha256").update(await readFile(path)).digest("hex"), metadata.sha256);
  assert.ok(metadata.duration > 0);
  return metadata;
}
const nativeFixtures = process.env.KATARUNE_NATIVE_MOTION_FIXTURES;
const nativeIdleId=randomUUID(), nativeWalkId=randomUUID(), nativeNodId=randomUUID();
const nativePack = nativeFixtures ? { ...base, grants: { actions: ["native-walk", "nod"], expressions: [] }, id: randomUUID(), idle: {base:nativeIdleId,variations:[]}, actions:[
  {id:nativeIdleId,key:"native-idle",name:"原生站立",playback:{kind:"loop",motion:join(nativeFixtures,"standby.bundle")}},
  {id:nativeWalkId,key:"native-walk",name:"原生行走",playback:{kind:"loop",motion:join(nativeFixtures,"walk.bundle")}},
  {id:nativeNodId,key:"nod",name:"VRMA 点头",playback:{kind:"oneShot",layer:"head",motion:fixture}},
] } : null;
const bodyFixture = join(output, "body-loop.vrma"), upperFixture = join(output, "upper-gesture.vrma");
await writePackageVrmaFixture(model, bodyFixture, false, [{ bone: "head", axis: [0, 0, 1], amplitude: .15 }, { bone: "leftUpperLeg", axis: [1, 0, 0], amplitude: .3 }, { bone: "rightUpperArm", axis: [0, 0, 1], amplitude: .1 }]);
await writePackageVrmaFixture(model, upperFixture, false, [{ bone: "rightUpperArm", axis: [0, 0, 1], amplitude: .7 }, { bone: "leftUpperLeg", axis: [1, 0, 0], amplitude: 1 }]);
const layered = { ...base, id: randomUUID(),
  grants: { actions: ["think", "nod", "greet", "hold-arms"], expressions: [] }, actions: [
  { id: builtinIds.think, key: "think", name: "思考", playback: { kind: "loop", motion: bodyFixture, layer: "body", blending: "override", blendSeconds: .2 } },
  { id: builtinIds.nod, key: "nod", name: "点头", playback: { kind: "oneShot", motion: fixture, layer: "head", blending: "additive", blendSeconds: .2 } },
  { id: builtinIds.greet, key: "greet", name: "问候", playback: { kind: "oneShot", motion: upperFixture, layer: "upperBody", blending: "override", blendSeconds: .2 } },
  { id: builtinIds["hold-arms"], key: "hold-arms", name: "抱臂", playback: { kind: "loop", motion: upperFixture, layer: "upperBody", blending: "override", blendSeconds: .2 } },
] };
const idleId = randomUUID();
const idleAction = { id: idleId, key: "idle", name: "基础待机", playback: { kind: "loop", motion: fixture } };
const pack = { ...base, grants: { actions: ["test-tilt"], expressions: ["happy"] }, id: randomUUID(), idle: { base: idleId, variations: [] }, actions: [
  { id: actionId, name: "测试倾头", description: "仅验收测试使用", key: "test-tilt", playback: { kind: "oneShot", motion: fixture } }, idleAction,
] };
const numberedId = randomUUID(), heldId = randomUUID();
const phasePack = { ...base, grants: { actions: ["001", "hold", "think", "talk"], expressions: [] }, id: randomUUID(), bindings: [{ role: "think", actionId: builtinIds.think }, { role: "talk", actionId: builtinIds.talk }], actions: [
  { id: numberedId, key: "001", name: "问候", playback: { kind: "oneShot", motion: fixture } },
  { id: heldId, key: "hold", name: "抱臂", playback: { kind: "loop", motion: fixture } },
  { id: builtinIds.think, key: "think", name: "思考", playback: { kind: "loop", enter: fixture, motion: fixture, exit: fixture } },
  { id: builtinIds.talk, key: "talk", name: "交谈", playback: { kind: "loop", motion: fixture } },
] };
const env = {
  ...process.env,
  KATARUNE_AVATAR_PIPE: "",
  KATARUNE_CHARACTER_PACKAGE: "",
};
async function validate(candidate, name, valid) {
  const input = join(output, `${name}.json`),
    result = join(output, `${name}-result.json`);
  await writeFile(input, JSON.stringify(candidate));
  await new Promise((done, fail) => {
    const player = spawn(
      executable,
      [
        "-batchmode",
        "-nographics",
        "--validate-package",
        input,
        "--validation-result",
        result,
        "-logFile",
        join(output, `${name}.log`),
      ],
      { env, stdio: "ignore", windowsHide: true },
    );
    const timer = setTimeout(() => {
      player.kill();
      fail(new Error("Validation timeout"));
    }, 45000);
    player.once("error", fail);
    player.once("exit", () => {
      clearTimeout(timer);
      done();
    });
  });
  const report = JSON.parse(await readFile(result, "utf8"));
  assert.equal(report.ok, valid, report.error);
  console.log(`[package-player] ${name}: ${valid ? "accepted" : "rejected"}`);
}
await validate(base, "default-empty-actions", true);
await validate(builtin, "default-idle-and-variations", true);
await validate(pack, "runtime-vrma", true);
if (nativePack) await validate(nativePack, "native-humanoid-and-vrma", true);
await validate({ ...pack, descriptorVersion: undefined }, "missing-descriptor-version", false);
await validate({ ...pack, descriptorVersion: 0 }, "obsolete-package-format", false);
await validate(phasePack, "phased-loop-and-oneshot", true);
await validate(layered, "independent-layers", true);
await validate({ ...layered, actions: [{ ...layered.actions[0], playback: { kind: "loop", motion: bodyFixture, layer: "body", blending: "additive" } }] }, "body-additive-rejected", false);
await validate({ ...phasePack, actions: [{ ...phasePack.actions[0], playback: { kind: "loop", motion: fixture, exit: unsupported } }] }, "unsupported-exit", false);
assert.match(await readFile(join(output, "default-empty-actions.log"), "utf8"), /KATARUNE_ADAPTIVE_IDLE_PREBAKED/);
assert.doesNotMatch(await readFile(join(output, "default-idle-and-variations.log"), "utf8"), /KATARUNE_ADAPTIVE_IDLE_(BAKED|CACHE|PREBAKED)/);
assert.doesNotMatch(await readFile(join(output, "runtime-vrma.log"), "utf8"), /KATARUNE_ADAPTIVE_IDLE_(BAKED|CACHE|PREBAKED)/);
// Change only glTF metadata to exercise a new imported model's preparation and
// cache reuse without mutating the distributed model or its skeleton/skin.
const originalModel = await readFile(model);
const jsonLength = originalModel.readUInt32LE(12);
const importedJson = JSON.parse(originalModel.subarray(20, 20 + jsonLength).toString("utf8"));
importedJson.asset.extras = { acceptanceImport: randomUUID() };
const jsonText = Buffer.from(JSON.stringify(importedJson));
const jsonChunk = Buffer.alloc(Math.ceil(jsonText.length / 4) * 4, 0x20);
jsonText.copy(jsonChunk);
const importedBytes = Buffer.concat([originalModel.subarray(0, 20), jsonChunk, originalModel.subarray(20 + jsonLength)]);
importedBytes.writeUInt32LE(importedBytes.length, 8);
importedBytes.writeUInt32LE(jsonChunk.length, 12);
const importedModel = join(output, "imported.vrm");
await writeFile(importedModel, importedBytes);
await validate({ ...base, model: importedModel }, "import-baked", true);
assert.match(await readFile(join(output, "import-baked.log"), "utf8"), /KATARUNE_ADAPTIVE_IDLE_BAKED chains=30 channels=128/);
await validate({ ...base, model: importedModel }, "import-cached", true);
assert.match(await readFile(join(output, "import-cached.log"), "utf8"), /KATARUNE_ADAPTIVE_IDLE_CACHE channels=128/);
await validate(
  { ...pack, actions: [{ ...pack.actions[0], playback: { kind: "oneShot", motion: unsupported } }] },
  "unsupported-tracks",
  false,
);
await validate({ ...base, model: fixture }, "invalid-model", false);

let socket,
  child,
  sequence = 0;
const messages = [];
const pipe = `katarune-package-test-${randomUUID()}`,
  server = createServer((connection) => {
    socket = connection;
    connection.setEncoding("utf8");
    let buffer = "";
    connection.on("data", (data) => {
      buffer += data;
      let end;
      while ((end = buffer.indexOf("\n")) >= 0) {
        messages.push({
          ...JSON.parse(buffer.slice(0, end)),
          sequence: sequence++,
        });
        buffer = buffer.slice(end + 1);
      }
    });
  });
const delay = (ms) => new Promise((done) => setTimeout(done, ms));
async function wait(predicate, after = -1) {
  const deadline = Date.now() + 20000;
  while (Date.now() < deadline) {
    const value = messages.find((m) => m.sequence > after && predicate(m));
    if (value) return value;
    await delay(20);
  }
  throw new Error(
    "Player reply timed out: " + JSON.stringify(messages.slice(-5)),
  );
}
function send(value) {
  socket.write(JSON.stringify(value) + "\n");
}
async function operation(operation, value, ok = true) {
  const id = randomUUID();
  if (operation.startsWith("action") || operation === "expression")
    send({
      type: "event",
      runId: "package-acceptance",
      event: {
        type: "tool-input-available",
        toolCallId: id,
        toolName: operation.startsWith("action") ? "avatar_action" : "set_expression",
        input: {},
      },
    });
  send({ id, operation, value, allowSpeech: true, toolCallId: id });
  const result = await wait((m) => m.type === "result" && m.id === id);
  assert.equal(result.ok, ok, result.error);
  return id;
}
const lifetime = setTimeout(() => {
  child?.kill();
  console.error("Player timed out");
  process.exit(1);
}, 600000);
try {
  await new Promise((done) => server.listen(`\\\\.\\pipe\\${pipe}`, done));
  const input = join(output, "startup.json");
  await writeFile(input, JSON.stringify(pack));
  child = spawn(
    executable,
    [
      "--opaque-window",
      "-screen-fullscreen",
      "0",
      "-screen-width",
      "800",
      "-screen-height",
      "720",
      "-logFile",
      join(output, "player.log"),
    ],
    {
      cwd: dirname(executable),
      windowsHide: !process.argv.includes("--visible"),
      stdio: "ignore",
      env: {
        ...env,
        KATARUNE_CHARACTER_PACKAGE: input,
        KATARUNE_AVATAR_PIPE: pipe,
        KATARUNE_SPEECH_CAPTURE: output,
        KATARUNE_CAPTURE_FPS: "20",
      },
    },
  );
  const ready = await wait((m) => m.type === "ready");
  assert.deepEqual(
    ready.capabilities.actions.map((a) => a.id),
    [actionId, idleId],
  );
  send({ type: "binding", epoch: 1 });
  await delay(1600);
  await operation("validate-package", JSON.stringify(pack));
  await operation(
    "validate-package",
    JSON.stringify({ ...pack, model: fixture }),
    false,
  );
  const action = await operation("action", actionId);
  await wait(
    (m) => m.type === "action" && m.id === action && m.status === "completed",
  );
  const canceled = await operation("action", actionId);
  await wait(
    (m) => m.type === "action" && m.id === canceled && m.status === "started",
  );
  await operation("desktop-action", "none");
  await wait(
    (m) => m.type === "action" && m.id === canceled && m.status === "cancelled",
  );
  await operation("session-reset", "2");
  await operation(
    "load-package",
    JSON.stringify({ ...pack, model: fixture }),
    false,
  );
  await operation("action", actionId); // Failed model load retained the old action catalog and model.
  await operation("session-reset", "3");
  const before = sequence - 1,
    nextPack = {
      ...pack,
      id: randomUUID(),
      actions: [{ ...pack.actions[0], id: nextActionId }, idleAction],
    };
  await operation("load-package", JSON.stringify(nextPack));
  const next = await wait((m) => m.type === "ready", before);
  assert.deepEqual(
    next.capabilities.actions.map((a) => a.id),
    [nextActionId, idleId],
  );
  await operation("action", actionId, false);
  const newAction = await operation("action", nextActionId);
  await wait(
    (m) => m.type === "action" && m.id === newAction && m.status === "started",
  );
  await operation("expression", "happy");
  // Keep motion regressions quiet. Audible playback/lipsync is explicitly opt-in.
  if (withAudio) {
    const wav = Buffer.alloc(44 + 24000 * 2);
    wav.write("RIFF");
    wav.writeUInt32LE(wav.length - 8, 4);
    wav.write("WAVEfmt ", 8);
    wav.writeUInt32LE(16, 16);
    wav.writeUInt16LE(1, 20);
    wav.writeUInt16LE(1, 22);
    wav.writeUInt32LE(24000, 24);
    wav.writeUInt32LE(48000, 28);
    wav.writeUInt16LE(2, 32);
    wav.writeUInt16LE(16, 34);
    wav.write("data", 36);
    wav.writeUInt32LE(wav.length - 44, 40);
    for (let i = 0; i < 24000; i++)
      wav.writeInt16LE(
        Math.round(Math.sin((i * Math.PI * 2 * 220) / 24000) * 8000),
        44 + i * 2,
      );
    const audio = join(output, "speech.wav");
    await writeFile(audio, wav);
    const speechId = randomUUID();
    send({ id: speechId, operation: "speech", value: audio });
    await wait(
      (m) => m.type === "speech" && m.id === speechId && m.status === "completed",
    );
  }
  send({ type: "user-subtitle", text: "角色包验收字幕" });
  await delay(300);
  await operation("session-reset", "4");
  const phaseBefore = sequence - 1;
  await operation("load-package", JSON.stringify(phasePack));
  const phaseReady = await wait(m => m.type === "ready", phaseBefore);
  assert.ok(phaseReady.capabilities.actions.some(a => a.semantic === "think" && a.kind === "loop"));
  assert.ok(phaseReady.capabilities.actions.some(a => a.key === "001" && a.kind === "oneShot"));
  const thinking = await operation("action", builtinIds["think"]);
  const thinkStarted = await wait(m => m.type === "action" && m.id === thinking && m.status === "started");
  assert.ok(thinkStarted.instanceId && thinkStarted.loop);
  await delay(6800); // Enter + more than one main clip duration must keep holding.
  assert.ok(!messages.some(m => m.type === "action" && m.id === thinking && m.status === "completed"));
  await operation("drain", "package-acceptance"); // A held pose cannot block drain or later gestures.
  await operation("load-package", JSON.stringify({ ...phasePack, actions: [{ ...phasePack.actions[0], playback: { kind: "loop", motion: fixture, exit: unsupported } }] }), false);
  const repeat = await operation("action", builtinIds["think"]);
  assert.equal((await wait(m => m.type === "action" && m.id === repeat && m.status === "started")).instanceId, thinkStarted.instanceId);
  const temporary = await operation("action", numberedId);
  await wait(m => m.type === "action" && m.id === temporary && m.status === "completed");
  await delay(3300); // The interrupted fixture loop must replay its 3 s enter before holding again.
  const restored = await operation("action", builtinIds["think"]);
  assert.equal((await wait(m => m.type === "action" && m.id === restored && m.status === "started")).instanceId, thinkStarted.instanceId);
  const finish = await operation("action-finish", builtinIds["think"]);
  await wait(m => m.type === "action" && m.id === finish && m.status === "completed");
  await wait(m => m.type === "action" && m.id === thinking && m.status === "completed");
  const talking = await operation("action", builtinIds["talk"]);
  await wait(m => m.type === "action" && m.id === talking && m.status === "started");
  const holding = await operation("action", heldId);
  await wait(m => m.type === "action" && m.id === holding && m.status === "started");
  // Explicit stage switches blend immediately. Disabling a loop is tested separately below.
  await wait(m => m.type === "action" && m.id === talking && m.status === "cancelled");
  const cancelledLoop = await operation("action-cancel", heldId);
  await wait(m => m.type === "action" && m.id === cancelledLoop && m.status === "completed");
  const noExitLoop = await operation("action", builtinIds["talk"]);
  const noExitStarted = await wait(m => m.type === "action" && m.id === noExitLoop && m.status === "started");
  const noExitFinish = await operation("action-finish", builtinIds["talk"]);
  const noExitEnded = await wait(m => m.type === "action" && m.id === noExitFinish && m.status === "completed");
  assert.equal(noExitEnded.instanceId, noExitStarted.instanceId);
  const lastShot = await operation("action", numberedId);
  await wait(m => m.type === "action" && m.id === lastShot && m.status === "started");
  const preempt = await operation("action", builtinIds["talk"]);
  await wait(m => m.type === "action" && m.id === preempt && m.status === "started");
  await wait(m => m.type === "action" && m.id === lastShot && m.status === "cancelled");
  await operation("action-cancel", builtinIds["talk"]);
  const cancelledShot = await operation("action", numberedId);
  await wait(m => m.type === "action" && m.id === cancelledShot && m.status === "started");
  const shotCancel = await operation("action-cancel", numberedId);
  await wait(m => m.type === "action" && m.id === shotCancel && m.status === "completed");
  await wait(m => m.type === "action" && m.id === cancelledShot && m.status === "cancelled");
  const finalShot = await operation("action", numberedId);
  await wait(m => m.type === "action" && m.id === finalShot && m.status === "completed");
  console.log("[package-player] loops: hold, idempotence, drain, gesture restore, optional exit, switch, cancel and failed-load retention passed");
  await operation("load-package", JSON.stringify(layered));
  const layeredBody = await operation("action", builtinIds["think"]);
  const layeredBodyStarted = await wait(m => m.type === "action" && m.id === layeredBody && m.status === "started");
  await delay(3300); // A full baseline cycle for comparing the lower-body mask.
  const upperLoop = await operation("action", builtinIds["hold-arms"]);
  const upperLoopStarted = await wait(m => m.type === "action" && m.id === upperLoop && m.status === "started");
  const upperShot = await operation("action", builtinIds["greet"]);
  const headShot = await operation("action", builtinIds["nod"]);
  await wait(m => m.type === "action" && m.id === upperShot && m.status === "started");
  await wait(m => m.type === "action" && m.id === headShot && m.status === "started");
  await operation("drain", "package-acceptance");
  await wait(m => m.type === "action" && m.id === upperShot && m.status === "completed");
  await wait(m => m.type === "action" && m.id === headShot && m.status === "completed");
  const resumedUpper = await operation("action", builtinIds["hold-arms"]);
  assert.equal((await wait(m => m.type === "action" && m.id === resumedUpper && m.status === "started")).instanceId, upperLoopStarted.instanceId);
  const continuousBody = await operation("action", builtinIds["think"]);
  assert.equal((await wait(m => m.type === "action" && m.id === continuousBody && m.status === "started")).instanceId, layeredBodyStarted.instanceId);
  await operation("action-cancel", builtinIds["hold-arms"]);
  await delay(300);
  const headOnly = await operation("action", builtinIds["nod"]);
  const headOnlyStarted = await wait(m => m.type === "action" && m.id === headOnly && m.status === "started");
  await wait(m => m.type === "action" && m.id === headOnly && m.status === "completed");
  const cancelHead = await operation("action", builtinIds["nod"]);
  await wait(m => m.type === "action" && m.id === cancelHead && m.status === "started");
  await operation("action-cancel", builtinIds["nod"]);
  await wait(m => m.type === "action" && m.id === cancelHead && m.status === "cancelled");
  await delay(300);
  await operation("action-cancel", builtinIds["think"]);
  console.log("[package-player] independent head and upper body, same-instance restore and targeted cancel passed");
  if (nativePack) {
    const before=sequence-1;
    await operation("load-package",JSON.stringify(nativePack));
    const nativeReady=await wait(m=>m.type==="ready",before);
    assert.deepEqual(nativeReady.capabilities.actions.map(a=>a.id),nativePack.actions.map(a=>a.id));
    const request=await operation("action",nativeWalkId);
    const started=await wait(m=>m.type==="action"&&m.id===request&&m.status==="started");
    await delay(1600);
    const nod=await operation("action",nativeNodId);await wait(m=>m.type==="action"&&m.id===nod&&m.status==="completed");
    const again=await operation("action",nativeWalkId);
    assert.equal((await wait(m=>m.type==="action"&&m.id===again&&m.status==="started")).instanceId,started.instanceId);
    // A replacement model loads the same bundles while the old model is alive.
    await operation("load-package",JSON.stringify({...nativePack,id:randomUUID()}));
    await operation("load-package",JSON.stringify({...nativePack,actions:[...nativePack.actions,{id:randomUUID(),key:"invalid",name:"invalid",playback:{kind:"oneShot",motion:unsupported}}]}),false);
    const retained=await operation("action",nativeWalkId);await wait(m=>m.type==="action"&&m.id===retained&&m.status==="started");
    await delay(1000);await operation("action-cancel",nativeWalkId);await delay(2300);
    const snapshots=(await readFile(join(output,"frames.jsonl"),"utf8")).trim().split("\n").map(JSON.parse).filter(f=>f.actionId===nativeWalkId);
    assert.ok(snapshots.length>15,"Native walk must actually render frames");
    assert.ok(Math.max(...snapshots.map(f=>angleBetween(f.legRotation,snapshots[0].legRotation)))>5,"Native gait must move the legs");
    console.log("[package-player] native walk, VRMA head overlay, shared replacement and failed-load retention passed");
  }
  const finalBefore = sequence - 1;
  await operation("load-package", JSON.stringify(base));
  assert.deepEqual(
    (await wait((m) => m.type === "ready", finalBefore)).capabilities.actions,
    [],
  );
  await operation("action", nextActionId, false);
  const builtinBefore = sequence - 1;
  await operation("load-package", JSON.stringify(builtin));
  const builtinReady = await wait(m => m.type === "ready", builtinBefore);
  assert.equal(builtinReady.capabilities.actions.length, builtin.actions.length);
  const builtinDance = builtinReady.capabilities.actions.find(action => action.kind === "performance");
  assert.equal(builtinDance?.id, builtin.actions.find(action => action.key === "sad-water")?.id);
  assert.equal(builtinDance?.label, "我的悲伤是水做的");
  const angelDance = builtin.actions.find(action => action.key === "redreaming-angel");
  assert.equal(builtinReady.capabilities.actions.find(action => action.id === angelDance?.id)?.label, "复梦天使");
  assert.equal(builtinReady.capabilities.actions.filter(a => a.idle).length, 1);
  assert.equal(builtinReady.capabilities.actions.find(a => a.key === "nod").layer, "head");
  // The same switch must govern authored idle variations, desktop and AI.
  const variation = builtin.idle.variations[0];
  const toggle = (actionId, enabled, action) => operation("update-action",
    JSON.stringify({ packageId: builtin.id, actionId, enabled, shared: !!action, ...(enabled && { action }) }));
  await toggle(variation, false);
  await operation("desktop-action", variation, false);
  await operation("action", variation, false);
  await toggle(variation, true);
  await operation("desktop-action", variation);
  await operation("desktop-action", "none");
  const sharedId = randomUUID();
  const shared = { id: sharedId, key: "shared-" + sharedId, name: "示例", description: "",
    playback: { kind: "oneShot", motion: fixture, blendSeconds: .2 } };
  await toggle(sharedId, true, shared);
  const playing = await operation("action", sharedId);
  await wait(m => m.type === "action" && m.id === playing && m.status === "started");
  await toggle(sharedId, false, shared);
  await operation("desktop-action", sharedId, false);
  await wait(m => m.type === "action" && m.id === playing && m.status === "completed");
  // Exercise the same desktop commands used by the manual picker, not only AI actions.
  await operation("desktop-action", builtinIds["think"]);
  await delay(2400);
  await operation("desktop-action", builtinIds["nod"]);
  await delay(1800);
  const encourage = builtin.actions.find(a => a.id === builtinIds["encourage"]).playback;
  const encourageDuration = (await nativeMotion(encourage.motion)).duration;
  await operation("desktop-action", builtinIds["encourage"]);
  await delay((encourageDuration + 2.2) * 1000); // Full-body one-shot, then Think enter and loop.
  await operation("desktop-action", builtinIds["talk"]);
  await delay(3300); // Stage blends directly into the next pose.
  await operation("desktop-action", "none");
  await delay(1600);
  const actualThink = await operation("action", builtinIds["think"]);
  const actualThinkStarted = await wait(m => m.type === "action" && m.id === actualThink && m.status === "started");
  await delay(2000);
  const actualGreet = await operation("action", builtinIds["greet"]), actualNod = await operation("action", builtinIds["nod"]);
  await wait(m => m.type === "action" && m.id === actualNod && m.status === "completed");
  await wait(m => m.type === "action" && m.id === actualGreet && m.status === "completed");
  const actualEncourage = await operation("action", builtinIds["encourage"]);
  await wait(m => m.type === "action" && m.id === actualEncourage && m.status === "completed");
  await delay(2200); // The same controller must reenter for a program-driven interruption too.
  const actualThinkRepeat = await operation("action", builtinIds["think"]);
  assert.equal((await wait(m => m.type === "action" && m.id === actualThinkRepeat && m.status === "started")).instanceId, actualThinkStarted.instanceId);
  await toggle(builtinIds.think, false);
  await operation("action", builtinIds.think, false);
  await wait(m => m.type === "action" && m.id === actualThink && m.status === "completed");
  await toggle(builtinIds.think, true);
  await operation("action", builtinIds.walk, false);
  // Exercise the actual stage selection without granting access to control clips.
  const testActions = builtin.actions.filter(a => builtin.grants.actions.includes(a.key));
  const observedLoops = [];
  for (const { id, playback } of testActions.filter(a => a.playback.kind !== "performance")) {
    const request = await operation("action", id);
    const started = await wait(m => m.type === "action" && m.id === request && m.status === "started");
    if (playback.kind === "loop") {
      // Authored phase boundaries must already meet; observe three complete wraps.
      const enter = playback.enter ? await nativeMotion(playback.enter) : null;
      const loop = await nativeMotion(playback.motion);
      const duration = enter?.duration ?? 0, loopDuration = loop.duration;
      if (enter) assert.ok(enter.boundaryError <= 0.00001, `${id}: native enter and loop curves must meet`);
      observedLoops.push({ id, instanceId: started.instanceId, layer: playback.layer, duration: loopDuration });
      // Wall time can advance while Unity clamps a long frame. Allow one extra
      // cycle, then verify three actual wraps from the captured animation clock.
      await delay((duration + loopDuration * 4 + .25) * 1000);
      const finish = await operation("action-finish", id);
      await wait(m => m.type === "action" && m.id === finish && m.status === "completed");
    }
    await wait(m => m.type === "action" && m.id === request && m.status === "completed");
  }
  const builtinDanceRequest = await operation("dance", builtinDance.id);
  await delay(600);
  await operation("session-reset", "");
  const builtinDanceStopped = await wait(message => message.type === "dance" && message.id === builtinDanceRequest && message.status === "cancelled");
  assert.equal(builtinDanceStopped.status, "cancelled", "Reset interrupts the real builtin dance");
  const angelRequest = await operation("dance", angelDance.id);
  await delay(600); await operation("session-reset", "");
  assert.equal((await wait(message => message.type === "dance" && message.id === angelRequest && message.status === "cancelled")).status, "cancelled");
  console.log("[package-player] body interactions and shared dances played, loops observed for three wraps, both performances started and reset");
  await delay(2400); // Capture a complete cycle of the real builtin humanoid idle.
  await new Promise((done) => {
    child.once("exit", done);
    child.kill();
  });
  const frames = (await readFile(join(output, "frames.jsonl"), "utf8"))
    .trim()
    .split("\n")
    .map(JSON.parse);
  const loopCoverage = observedLoops.map(action => {
    const lane = frame => frame.performance.match(new RegExp(`${action.layer}\\[([^\\]]*)\\]`))?.[1] ?? "";
    const own = frames.map(lane).filter(value => value.includes(`instance=${action.instanceId};`));
    const loop = own.filter(value => value.includes("phase=Loop;")).map(value => Number(value.match(/time=([\d.]+)/)[1]));
    const wraps = loop.filter((time, i) => i > 0 && loop[i - 1] - time > action.duration / 2).length;
    assert.ok(wraps >= 3, `${action.id} must render at least three full loop wraps, saw ${wraps}`);
    return { id: action.id, wraps, frames: loop.length, firstLoopTime: loop[0], phaseBoundaryClosed: true };
  });
  assert.ok(frames.some((f) => f.actionId === actionId));
  assert.ok(frames.some((f) => f.actionId === nextActionId));
  const parallelFrames = frames.filter(f => new RegExp(`body\\[action=${builtinIds["think"]};`).test(f.performance) && new RegExp(`upperBody\\[action=${builtinIds["greet"]};`).test(f.performance) && new RegExp(`head\\[action=${builtinIds["nod"]};`).test(f.performance));
  assert.ok(parallelFrames.length > 3, "All three layers must run in the same rendered frames");
  const manualThinkInstance = frames.find(f => f.performance.startsWith(`body[action=${builtinIds.think};`) && !f.performance.includes(layeredBodyStarted.instanceId) && !f.performance.includes(thinkStarted.instanceId))?.performance.match(/body\[.*?instance=([^;]+)/)?.[1];
  assert.ok(manualThinkInstance);
  const bodyInstance = f => f.performance.match(/^body\[.*?instance=([^;]*)/)?.[1];
  const manualThinkFrames = frames.filter(f => bodyInstance(f) === manualThinkInstance);
  const phaseOrder = motionFrames => motionFrames.map(f => f.performance.match(/^body\[.*?phase=(\w+)/)?.[1]).filter((phase, index, phases) => phase !== phases[index - 1]);
  assert.deepEqual(phaseOrder(manualThinkFrames), ["Enter", "Loop", "Enter", "Loop"], "Manual full-body interruption must reenter; independent nod must not");
  const programThinkFrames = frames.filter(f => bodyInstance(f) === actualThinkStarted.instanceId);
  assert.deepEqual(phaseOrder(programThinkFrames), ["Enter", "Loop", "Enter", "Loop", "Exit"], "Program requests must use the same reentry rule as the manual picker");
  assert.ok(manualThinkFrames.some(f => new RegExp(`head\\[action=${builtinIds["nod"]};`).test(f.performance)), "Manual head selection must preserve the held body instance");
  const manualTalkInstance = frames.find(f => new RegExp(`body\\[action=${builtinIds["talk"]};`).test(f.performance) && f.time > manualThinkFrames[0].time)?.performance.match(/body\[.*?instance=([^;]+)/)?.[1];
  assert.ok(manualTalkInstance);
  const manualTalkFrames = frames.filter(f => bodyInstance(f) === manualTalkInstance);
  assert.deepEqual(phaseOrder(manualTalkFrames), ["Enter", "Loop", "Exit"], "Manual none must play the active pose's exit");
  const firstParallel = parallelFrames[0];
  assert.ok(Math.max(...parallelFrames.map(f => angleBetween(f.legRotation, firstParallel.legRotation))) > 1, "Body legs must continue moving beneath both gestures");
  assert.ok(Math.max(...parallelFrames.map(f => angleBetween(f.armRotation, firstParallel.armRotation))) > 3, "Upper layer must actually move the arm");
  assert.ok(Math.max(...parallelFrames.map(f => angleBetween(f.headRotation, firstParallel.headRotation))) > 1, "Head layer must actually move the head");
  const fixtureBodyFrames = frames.filter(f => f.performance.includes(layeredBodyStarted.instanceId));
  const bodyTime = f => Number(f.performance.match(/^body\[.*?time=([\d.]+)/)?.[1]);
  const firstUpperTime = fixtureBodyFrames.find(f => f.performance.includes(`upperBody[action=${builtinIds["hold-arms"]};`)).time;
  // An inactive lane can still be fading out. Use the settled body-only cycle
  // recorded before either overlay, not frames during their return blend.
  const lowerBaseline = fixtureBodyFrames.filter(f => f.time >= fixtureBodyFrames[0].time + .25 && f.time < firstUpperTime
    && f.performance.includes("upperBody[action=idle;") && f.performance.includes("head[action=idle;"));
  const maskedFrames = fixtureBodyFrames.filter(f => f.performance.includes(`upperBody[action=${builtinIds["greet"]};`));
  assert.ok(lowerBaseline.length > 10 && maskedFrames.length > 10);
  const maskErrors = maskedFrames.map(f => {
    const closest = lowerBaseline.reduce((a, b) => Math.abs(bodyTime(a)-bodyTime(f)) < Math.abs(bodyTime(b)-bodyTime(f)) ? a : b);
    return angleBetween(f.legRotation, closest.legRotation);
  });
  assert.ok(Math.max(...maskErrors) < 2, "Upper gesture's deliberately large leg curve must be masked out while the body's own leg curve continues");
  const headOnlyFrames = fixtureBodyFrames.filter(f => f.performance.includes(headOnlyStarted.instanceId));
  const headErrors = headOnlyFrames.filter(f => {
    const time = Number(f.performance.match(/head\[.*?time=([\d.]+)/)?.[1]); return time > .25 && time < 2.8;
  }).map(f => {
    const closest = lowerBaseline.reduce((a,b) => Math.abs(bodyTime(a)-bodyTime(f)) < Math.abs(bodyTime(b)-bodyTime(f)) ? a : b);
    const time = Number(f.performance.match(/head\[.*?time=([\d.]+)/)?.[1]);
    const wave = time < .75 ? time/.75 : time < 1.5 ? (1.5-time)/.75 : time < 2.25 ? (time-1.5)/.75 : (3-time)/.75;
    return Math.abs(angleBetween(f.headRotation, closest.headRotation) - .4 * wave * 180/Math.PI);
  });
  assert.ok(headErrors.length > 10 && Math.max(...headErrors) < 2, "Head delta must add to the moving body head, rather than replacing its absolute pose");
  const rotations = frames.map((f) => f.headRotation.z);
  assert.ok(
    Math.max(...rotations) - Math.min(...rotations) > 0.05,
    "VRMA must actually move the head bone",
  );
  assert.ok(frames.some((f) => f.subtitle.includes("角色包验收字幕")));
  const idleEnd = frames.at(-1).time;
  const builtinIdleFrames = frames.filter((f) => f.time >= idleEnd - 2);
  assert.ok(builtinIdleFrames.length > 10, "The builtin idle must keep updating over a full cycle");
  const firstIdleRotation = builtinIdleFrames[0].headRotation;
  const idleMotionDegrees = Math.max(...builtinIdleFrames.map((f) => {
    const q = f.headRotation;
    const dot = Math.min(1, Math.abs(q.x * firstIdleRotation.x + q.y * firstIdleRotation.y + q.z * firstIdleRotation.z + q.w * firstIdleRotation.w));
    return 2 * Math.acos(dot) * 180 / Math.PI;
  }));
  assert.ok(idleMotionDegrees > 0.1, "The real builtin idle must move the retargeted head, not hold a fixed pose");
  if (withAudio) assert.ok(
    frames.some((f) => Math.max(f.aa, f.ih, f.ou, f.ee, f.oh) > 0.02),
    "Speech still drives lipsync",
  );
  await writeFile(
    join(output, "messages.json"),
    JSON.stringify(messages, null, 2),
  );
  await writeFile(
    join(output, "acceptance.json"),
    JSON.stringify({
      passed: true,
      output,
      idle: true,
      builtinIdleAndVariations: true,
      builtinIdleMotionDegrees: idleMotionDegrees,
      phasedLoopsAndOneShots: true,
      manualLoopSwitchAndExit: true,
      interruptedPoseReentersForManualAndProgram: true,
      independentLayers: true,
      defaultAndSharedActions: builtin.actions.length,
      builtinDanceStartedAndReset: true,
      loopCoverage,
      maximumLowerMaskErrorDegrees: Math.max(...maskErrors),
      maximumHeadAdditiveErrorDegrees: Math.max(...headErrors),
      actions: true,
      cancellation: true,
      failedLoadPreserved: true,
      crossPackageIds: true,
      speechLipsync: withAudio ? true : null,
      subtitles: true,
    }),
  );
  console.log(
    `[package-player] actual playback, retargeting, cancellation, switch, failure retention${withAudio ? ", speech" : ""} and subtitle passed: ${output}`,
  );
} finally {
  clearTimeout(lifetime);
  socket?.destroy();
  server.close();
  child?.kill();
}

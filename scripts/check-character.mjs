import { randomUUID } from "node:crypto";
import { mkdir, open, readFile, realpath, stat } from "node:fs/promises";
import { execFileSync } from "node:child_process";
import { statSync } from "node:fs";
import { basename, dirname, isAbsolute, join, relative, resolve, sep } from "node:path";
import { createInterface } from "node:readline";
import { loadBodyLibrary } from "../src/main/characters/bodyLibrary.ts";
import { extractPackage, hashFile, trustedPrefab, parsePackageManifest, readImageHeader, validateCameraGlb, validatePackageSrt } from "../src/main/characters/packageArchive.ts";
import { createRuntimeCharacterPackage } from "../src/main/characters/runtimeCharacterPackage.ts";
import { packageAnimationFiles, packageAudioFiles, packageCameraFiles, packageSubtitleFiles } from "../src/shared/characterPackages.ts";
import { AVATAR_CAMERA_VIEWS } from "../src/shared/avatarCamera.ts";
import { loadPrefabCharacter } from "./native-character.mjs";
import { preflight } from "./character-preflight.mjs";

export async function checkInput(args, stage) {
  const validateOnly = args.includes("--validate-only");
  const inputs = args.filter(arg => arg !== "--validate-only" && arg !== "list");
  const errors = [];
  let runtime, report;
  try {
    if (inputs.length > 1) throw new Error("请指定一个人物包或目录。");
    runtime = await loadCheckPackage(inputs[0], stage, errors);
    // The local builder writes the model inspection alongside the archive.
    // Keep it outside the imported files and verify its digest against the extracted model.
    const info = runtime.originalMotionJson && /\.katarune-character$/i.test(inputs[0] ?? "")
      ? inputs[0].replace(/\.katarune-character$/i, ".prefab.bundle.info.json") : undefined;
    report = await preflight(runtime, errors, info);
  } catch (error) {
    errors.push(...(error.issues?.map(i => i.path.join(".") + " " + i.message) ?? [error.message]));
    report = { ok: false, errors, ai: null };
  }
  if (validateOnly || !report.ok) {
    await new Promise(done => process.stdout.write(JSON.stringify(report, null, 2) + "\n", done));
    process.exit(report.ok ? 0 : 1);
  }
  console.log("静态检查通过，模型通道", report.channels.join(" / ") || "无");
  return runtime;
}

// The check session is local and disposable. Never install the character or read IDs from a supplied package.
async function loadCheckPackage(input = "resources/characters/default-package", stage, errors) {
  if (input.startsWith("prefab:")) {
    const runtime = await loadPrefabCharacter(input.slice(7));
    for (const path of [...packageAnimationFiles(runtime), ...packageAudioFiles(runtime),
      ...packageSubtitleFiles(runtime), ...packageCameraFiles(runtime)]) {
      const info = await stat(path).catch(() => null);
      if (!info?.isFile() || !info.size) errors.push("缺少开发样本资源 " + basename(path));
    }
    return runtime;
  }
  let root = await realpath(input);
  let archive;
  if (!(await stat(root)).isDirectory()) {
    if (/\.(zip|katarune-character)$/i.test(root)) {
      const folder = join(stage, "resources");
      await mkdir(folder);
      archive = await extractPackage(root, folder, new AbortController().signal, () => {});
      root = await realpath(folder);
    } else if (basename(root) === "manifest.json") root = dirname(root);
    else throw new Error("请选择人物目录、manifest.json、.zip 或 .katarune-character。");
  }

  const files = new Map();
  async function verify(file, type, limit, validate) {
    if (!type.test(file)) throw new Error("资源类型无效 " + file);
    const path = await realpath(resolve(root, file)).catch(() => null);
    if (!path) throw new Error("缺少资源 " + file);
    const local = relative(root, path);
    if (isAbsolute(local) || local.startsWith(".." + sep) || local === "..")
      throw new Error("资源越出人物目录 " + file);
    const info = await stat(path);
    if (!info.isFile() || !info.size || info.size > limit * 1024 ** 2)
      throw new Error("资源为空或过大 " + file);
    if (validate) validate(await readFile(path));
    if (/\.(bundle|vrma)$/i.test(file)) {
      const handle = await open(path, "r");
      try {
        const header = Buffer.alloc(12);
        await handle.read(header, 0, header.length, 0);
        if (/\.bundle$/i.test(file) ? header.toString("ascii", 0, 8) !== "UnityFS\0" :
          header.readUInt32LE(0) !== 0x46546c67 || header.readUInt32LE(4) !== 2 || header.readUInt32LE(8) !== info.size)
          throw new Error("动画文件头无效。");
      } finally { await handle.close(); }
    }
    files.set(file, path);
  }
  async function check(file, ...options) {
    try { await verify(file, ...options); }
    catch (error) { errors.push(file + " · " + error.message); }
  }
  await verify("manifest.json", /\.json$/, 1);
  const manifest = parsePackageManifest(new TextDecoder("utf-8", { fatal: true }).decode(await readFile(files.get("manifest.json"))));
  if (manifest.model.endsWith(".prefab.bundle")) {
    await verify(manifest.model, /\.prefab\.bundle$/, 512);
    const signal = new AbortController().signal;
    const hash = await hashFile(files.get(manifest.model), signal);
    if (manifest.native && hash !== manifest.native.modelSha256) throw new Error("原生模型校验失败");
    if (!manifest.native) files.set(manifest.model, await trustedPrefab(resolve(".test-dist/native-characters"), hash, signal));
  } else await check(manifest.model, /\.vrm$/i, 512);
  for (const path of [manifest.portrait, manifest.thumbnail].filter(Boolean))
    await check(path, /\.(png|jpe?g|webp)$/i, 25, bytes => {
      const { width, height, mime } = readImageHeader(bytes);
      const format = path.split(".").at(-1).toLowerCase().replace(/^jpg$/, "jpeg");
      if (!width || !height || width > 4096 || height > 4096 || mime !== "image/" + format)
        throw new Error("图片格式或尺寸无效。");
    });
  for (const path of packageAnimationFiles(manifest)) await check(path, /\.(vrma|bundle)$/i, 128);
  for (const path of packageAudioFiles(manifest)) await check(path, /\.(wav|mp3|ogg|flac|aiff?|aac|m4a)$/i, 128);
  for (const path of packageSubtitleFiles(manifest)) await check(path, /\.srt$/i, 1, validatePackageSrt);
  for (const path of packageCameraFiles(manifest)) await check(path, /\.glb$/i, 16, validateCameraGlb);
  if (!errors.length) for (const path of archive ?? [])
    if (!files.has(path) && !["LICENSE.txt", "CREDITS.txt"].includes(path))
      errors.push("包中存在未引用文件 " + path);
  const actions = manifest.actions.map(action => ({ ...action, id: randomUUID() }));
  return createRuntimeCharacterPackage({ id: randomUUID(), manifest, actions }, file => files.get(file),
    manifest.bodyType ? await loadBodyLibrary(resolve("resources/characters/body-types")) : undefined);
}

// Use the Player's manual controls, including for entries the creator kept private from AI.
export function previewControls(caps, aiWhitelist, send, stop, stage) {
  const items = [
    ...caps.actions.map(a => ({ type: a.kind, key: a.key, name: a.label, ai: aiWhitelist.actions.includes(a.key), value: a.id })),
    ...caps.expressions.filter(key => key !== "neutral").map(key => {
      const item = caps.expressionOptions?.find(e => e.key === key);
      return { type: "expression", key, name: item?.name ?? key, ai: aiWhitelist.expressions.includes(key), value: key };
    }),
  ];
  function list() {
    console.table(Object.fromEntries(items.map(({ type, key, name, ai }, i) =>
      [i + 1, { 类型: type, 标识: key, 名称: name, AI: ai ? "允许" : "关闭" }])));
    console.log("输入编号试播，或输入 a 动作标识 / e 表情标识。stop 复位，list 查看列表，q 退出。");
    console.log("镜头", AVATAR_CAMERA_VIEWS.join(" / "));
    console.log("面部  blink  |  gaze mouse / camera / none  |  speech [本地音频路径]");
    console.log("物理  walk / run / turn 自动走跑转身后停止，move 开启键盘移动，Esc 退出移动。");
  }
  let cameraRequest;
  function camera(cameraView, adjusting = false) {
    cameraRequest = randomUUID();
    send({ type: "window-layout", value: JSON.stringify({
      requestId: cameraRequest, mode: "immersive", cameraView, applyGeometry: false, adjusting,
    }) });
  }
  const pending = new Map();
  function play(operation, value, label) {
    const id = randomUUID();
    pending.set(id, label);
    send({ id, operation, value });
  }
  let speechId;
  function speak(input) {
    const text = "你好，今天过得怎么样？我们一起去散步吧。";
    const path = input ? resolve(input.replace(/^"|"$/g, "")) : join(stage, "speech.wav");
    if (!input && !statSync(path, { throwIfNoEntry: false })) {
      // A local Windows voice supplies a repeatable sample without a provider or credentials.
      execFileSync("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", `
        $ErrorActionPreference = "Stop"
        Add-Type -AssemblyName System.Speech
        $voice = New-Object System.Speech.Synthesis.SpeechSynthesizer
        try {
          $voice.SetOutputToWaveFile($env:KATARUNE_CHECK_WAV)
          if ($voice.Voice.Culture.Name -like "zh-*") { $voice.Speak($env:KATARUNE_CHECK_LINE) }
          else { $voice.Speak("Hello, how are you today? Let's take a walk together.") }
        } finally { $voice.Dispose() }
      `], { windowsHide: true, timeout: 15000, stdio: "ignore",
        env: { ...process.env, KATARUNE_CHECK_WAV: path, KATARUNE_CHECK_LINE: text } });
    }
    if (!statSync(path).isFile() || !/\.(wav|mp3|ogg|flac|aiff?|aac|m4a)$/i.test(path))
      throw new Error("请提供本地语音文件。");
    speechId = randomUUID();
    send({ id: speechId, operation: "speech", value: path, text: input ? "" : text });
  }
  let moving = false, turnTimer, stopTimer, exitTimer;
  function direction(x, z, walkHeld = false) {
    send({ type: "window-move-input", value: JSON.stringify({ x, z, walkHeld }) });
  }
  function finishMove() {
    clearTimeout(turnTimer);
    clearTimeout(stopTimer);
    clearTimeout(exitTimer);
    if (!moving) return;
    moving = false;
    direction(0, 0);
    camera("fullbody");
  }
  function move(choice) {
    finishMove();
    play("desktop-action", "none", "停止动作");
    play("background", "movement-range", "移动测试场");
    moving = true;
    camera("fullbody", true);
    if (choice === "move") return;
    direction(0, 1, choice === "walk");
    if (choice === "turn") turnTimer = setTimeout(() => direction(0, -1), 1200);
    stopTimer = setTimeout(() => direction(0, 0), 2400);
    exitTimer = setTimeout(finishMove, 3400);
  }
  const terminal = createInterface({ input: process.stdin, output: process.stdout });
  terminal.on("SIGINT", stop);
  terminal.on("line", line => {
    const choice = line.trim();
    if (choice === "q") return stop();
    if (choice === "list") return list();
    if (choice === "blink") return play("blink", "once", "眨眼");
    if (/^gaze (mouse|camera|none)$/.test(choice)) return play("gaze", choice.slice(5), choice);
    if (choice === "speech" || choice.startsWith("speech ")) {
      try { speak(choice.slice(6).trim()); }
      catch { console.warn("测试音频不可用，请用 speech 指定本地 WAV 文件。"); }
      return;
    }
    if (["walk", "run", "turn", "move"].includes(choice)) return move(choice);
    if (AVATAR_CAMERA_VIEWS.includes(choice)) { finishMove(); return camera(choice); }
    if (choice === "stop") {
      finishMove();
      if (speechId) send({ id: randomUUID(), operation: "speech-stop", value: speechId });
      play("desktop-action", "none", "停止动作");
      return play("desktop-affect", "neutral", "表情复位");
    }
    const item = items.find((entry, i) => choice === String(i + 1) ||
      choice === (entry.type === "expression" ? "e " : "a ") + entry.key);
    if (!item) return console.warn("未找到该条目，输入 list 查看可用项。");
    if (item.type !== "expression") finishMove();
    play(item.type === "expression" ? "desktop-affect" : "desktop-action", item.value, item.key);
  });
  camera("fullbody");
  list();
  return {
    close() {
      moving = false;
      finishMove();
      terminal.close();
    },
    receive(message) {
      if (message.type === "window-state" && moving && !message.adjusting && !message.requestId) finishMove();
      if ((message.type === "speech" || message.type === "result") && message.id === speechId && speechId) {
        console.log("测试语音", message.error || message.status);
        if (message.status !== "started") speechId = null;
      }
      if (message.type === "window-state" && message.requestId === cameraRequest)
        console.log("当前镜头", message.cameraView);
      if (message.type === "result" && pending.has(message.id)) {
        console.log(pending.get(message.id), message.ok ? "已执行" : message.error);
        pending.delete(message.id);
      }
      if (message.type === "dance" && message.error) console.warn(message.error);
    },
  };
}

import { spawn } from "node:child_process";
import { createHash, randomUUID } from "node:crypto";
import { once } from "node:events";
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { basename, dirname, join, resolve } from "node:path";
import { parseArgs } from "node:util";
import { z } from "zod";
import { prefabId } from "./native-character.mjs";
import { displaySlots } from "./character-controls.mjs";
import { characterPlan, checkBodyMeshes, json } from "./character-plan.mjs";
import { inspectInput } from "./check-character.mjs";
import { originalPackage } from "./build-original.mjs";
import { renderBatch } from "./character-preview.mjs";
import { writeArchive } from "./build-character-packs.mjs";
import { bodyRoot } from "./body-types.mjs";
import { loadBodyLibrary } from "../src/main/characters/bodyLibrary.ts";
import { hashFile } from "../src/main/characters/packageArchive.ts";
import { packageOptionsSchema } from "../src/shared/characterPackages.ts";

const { values: options, positionals: [command, ...ids] } = parseArgs({
  allowPositionals: true,
  options: {
    name: { type: "string" }, model: { type: "string" },
    workspace: { type: "string" }, source: { type: "string" }, output: { type: "string" }, controls: { type: "string" },
    "cab-map": { type: "string" }, "game-dir": { type: "string" }, editor: { type: "string" },
    player: { type: "string" }, shots: { type: "boolean" }, scan: { type: "boolean" },
    action: { type: "string" }, help: { type: "boolean" },
  },
});
if (options.help || !command) {
  console.log(`npm run character -- init <ID> --workspace <工作目录> --model <Avatar_...> --name <显示名>
npm run character -- <extract|plan|build|pack|verify> <角色 ID ...|all> --workspace <工作目录>
从 角色配置/<id>.json 读取身份与制作信息。build 复用已验证的提取目录，缺少时自动提取。
pack 只对已完成 Unity 构建且制作计划未变化的缓存重新组包。
--source <提取根目录>   --output <成品目录>   --shots  实机截取各段动作
--controls <控制数据根目录>  覆盖角色配置 controlsVersion 指定的 控制数据/<版本>
--scan  逐帧检查待机和编队动作，保存变化最大的前后帧，可与 --shots 合用
--action <动作键>  只复查指定动作，例如 verify aino --scan --action entrance
--cab-map <索引文件>    --game-dir <资源块目录>  仅提取时需要
--editor <Unity.exe>    --player <开发 Player>   默认使用工程对应的编辑器和本地开发版。`);
  process.exit(0);
}
if (!["init", "extract", "plan", "build", "pack", "verify"].includes(command) || !ids.length)
  throw new Error("请指定操作和角色 ID，使用 --help 查看用法。");
if (options.controls !== undefined && (!["plan", "build", "pack"].includes(command) || !options.controls))
  throw new Error("--controls 需要配合 plan、build 或 pack 指定补充控制数据根目录。");
if ((options.shots || options.scan) && !["build", "pack", "verify"].includes(command))
  throw new Error("--shots 和 --scan 适用于 build、pack 或 verify。");
if (options.action !== undefined && (command !== "verify" || !(options.shots || options.scan) || !prefabId.safeParse(options.action).success))
  throw new Error("--action 需要与 verify 和 --shots 或 --scan 配合使用。");
const workspace = options.workspace ?? process.env.KATARUNE_CHARACTER_WORK;
if (!workspace) throw new Error("请指定 --workspace 或 KATARUNE_CHARACTER_WORK。");
const work = resolve(workspace);
const repo = resolve(import.meta.dirname, "..");
const project = join(repo, "unity", "KataruneAvatar");
const configuration = join(work, "角色配置");
const cache = join(work, ".制作缓存");
const player = resolve(options.player ?? process.env.KATARUNE_AVATAR_PLAYER ??
  join(project, "Builds", "Windows-v1", "KataruneAvatar.exe"));
const release = z.string().regex(/^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$/);
const identity = z.looseObject({
  id: prefabId, modelName: z.string().regex(/^Avatar_[A-Za-z0-9_]+$/),
  propPrefix: z.string().regex(/^[A-Za-z0-9_]+$/).optional(),
  openStates: z.record(z.string().regex(/^OPEN_STATE_[A-Z0-9_]+$/), z.boolean()).optional(),
  controlsVersion: release.optional(),
  options: packageOptionsSchema.optional(),
  optionBindings: z.record(z.string(), z.union([
    z.strictObject({ gate: z.string().regex(/^OPEN_STATE_[A-Z0-9_]+$/), active: z.boolean() }),
    z.strictObject({ presets: z.record(z.string(), z.string().regex(/^[A-Za-z0-9_]+$/)) }),
  ])).optional(),
  version: release, sourceVersion: release.optional(),
  name: z.string().trim().min(1).max(80), packageId: z.uuid(), persona: z.string().optional(),
  bodyType: z.enum(["girl", "loli", "lady"]), standingRootY: z.number().min(0).max(.12).optional(),
  actions: z.array(z.object({ key: prefabId, name: z.string().min(1), description: z.string().min(1) })).min(1).optional(),
  entrance: prefabId.optional(), idleVariations: z.array(prefabId).optional(),
});
if (command === "init") {
  if (ids.length !== 1 || ids[0] === "all" || !options.name || !options.model)
    throw new Error("init 需要一个角色 ID、--model 和 --name。");
  const profile = identity.parse({ id: ids[0], name: options.name, modelName: options.model,
    packageId: randomUUID(), version: "1.0.0", sourceVersion: "1.0.0",
    bodyType: options.model.split("_")[1]?.toLowerCase() });
  mkdirSync(configuration, { recursive: true });
  writeFileSync(join(configuration, profile.id + ".json"), JSON.stringify(profile, null, 2) + "\n", { flag: "wx" });
  console.log("已新建角色配置", profile.id, "。可按需填写 persona 和 standingRootY。");
  process.exit(0);
}
function save(file, value) {
  mkdirSync(dirname(file), { recursive: true });
  writeFileSync(file, JSON.stringify(value, null, 2) + "\n", "utf8");
}
function job(key) {
  const id = prefabId.parse(key);
  const spec = identity.parse(json(join(configuration, id + ".json")));
  if (id !== spec.id || spec.bodyType !== spec.modelName.split("_")[1].toLowerCase())
    throw new Error("角色配置与文件名或体型不符 " + id);
  const dir = join(cache, spec.version, id);
  const source = join(options.source ? resolve(options.source) : join(work, "角色提取文件", spec.sourceVersion ?? spec.version),
    id + "_" + spec.modelName);
  const review = join(work, "制作报告", spec.version, id);
  return { spec, id, dir, source, config: join(dir, "config.json"), bundles: join(dir, "bundles"),
    archive: join(options.output ? resolve(options.output) : join(work, "人物包", spec.version), id + ".zip"),
    review, inspection: options.action ? join(review, "单项", options.action) : review };
}
const keys = ids.length === 1 && ids[0] === "all" ?
  readdirSync(configuration).filter(k => k.endsWith(".json")).map(k => k.slice(0, -5)).sort() : ids;
const jobs = keys.map(job);
if (!jobs.length || new Set(jobs.map(j => j.spec.packageId)).size !== jobs.length)
  throw new Error("角色清单为空或包含重复的 packageId。");
const sha = path => hashFile(path, new AbortController().signal);
async function run(file, args, env = {}, timeout = 0) {
  const child = spawn(file, args, { cwd: repo, stdio: "inherit", windowsHide: true, timeout, env: { ...process.env, ...env } });
  const [code, signal] = await once(child, "close");
  if (code !== 0) throw new Error(`${basename(file)} 退出 ${code ?? signal}`);
}

async function extract(list) {
  if (!list.length) return;
  const map = options["cab-map"] ?? process.env.KATARUNE_CAB_MAP;
  if (!map || !existsSync(map)) throw new Error("首次提取请指定 --cab-map 或 KATARUNE_CAB_MAP。");
  const project = join(repo, "tools", "AssetExporter");
  const bin = join(cache, "exporter");
  await run("dotnet", ["build", project, "-c", "Release", "-o", bin, "-p:NuGetAudit=false"]);
  const staging = mkdtempSync(join(cache, "extract-"));
  const roster = join(staging, "roster.json");
  save(roster, list.map(({ spec }) => ({
    id: spec.id, modelName: spec.modelName, propPrefix: spec.propPrefix,
    effectSources: Object.fromEntries(Object.entries(spec.effects ?? {}).filter(([, e]) => e.source)
      .map(([name, e]) => [name, e.source])),
  })));
  // Run the apphost so the native FBX library resolves beside the exporter.
  await run(join(bin, "AssetExporter.exe"), ["extract", "--catalog", join(project, ".cache", "catalog.json"),
    "--cab-map", resolve(map), "--roster", roster, "--out", staging,
    ...(options["game-dir"] ? ["--game-dir", resolve(options["game-dir"])] : [])]);
  for (const item of list) {
    const folder = join(staging, basename(item.source));
    const integrity = json(join(folder, "integrity.json"));
    if (!integrity.ok || integrity.errors.length || integrity.id !== item.id || existsSync(item.source))
      throw new Error("不完整的提取或目标已存在 " + item.id);
    mkdirSync(dirname(item.source), { recursive: true });
    renameSync(folder, item.source);
  }
}
async function editor(method, log, env) {
  const version = readFileSync(join(project, "ProjectSettings", "ProjectVersion.txt"), "utf8")
    .match(/^m_EditorVersion: (.+)$/m)?.[1]?.trim();
  if (!version) throw new Error("无法确认工程的 Unity 版本。");
  const executable = options.editor ?? process.env.KATARUNE_UNITY_EDITOR;
  const args = ["-executeMethod", "Katarune.Avatar.Editor." + method];
  if (executable) {
    await run(resolve(executable), ["-batchmode", "-quit", "-projectPath", project, "-logFile", log, ...args], env, 3600000);
  } else {
    await run("unity", ["run", project, "--editor-version", version, "--timeout", "3600", "--", ...args], env);
  }
}
// A missing target alone is not proof of an obsolete track. Reopen the review
// if the source, scheduled clips, bound switches or unbound channels change.
function effectFindings(config, built, warnings, review) {
  const sourceGaps = built.sourceGaps ?? [];
  if (!review) return { warnings, sourceGaps, sourceLegacy: [] };
  const effect = config.effects.find(e => e.name === review.effect);
  if (!effect) return { warnings, sourceGaps, sourceLegacy: [] };
  const hash = createHash("sha256");
  const dir = dirname(effect.effectJson);
  for (const file of [effect.effectJson, join(dir, "Controllers.json"), join(dir, "Animations", "ClipBindings.json"),
    ...effect.layers.map(l => l.clip)]) hash.update(readFileSync(file));
  hash.update(JSON.stringify(effect.layers.map(({ clip, ...layer }) => ({ ...layer, file: basename(clip) }))));
  const observed = sourceGaps.filter(g => g.effect === effect.name);
  const cached = !built.sourceGaps && createHash("sha256").update(JSON.stringify([built, warnings])).digest("hex") === review.receiptHash;
  if (hash.digest("hex") !== review.sha256 ||
      (!cached && JSON.stringify(observed) !== JSON.stringify(review.layers)))
    return { warnings, sourceGaps, sourceLegacy: [], reviewRequired: true };
  return {
    warnings: cached ? warnings.filter((_, index) => !review.legacyIndices.includes(index)) : warnings,
    sourceGaps: sourceGaps.filter(g => g.effect !== effect.name),
    sourceLegacy: review.layers,
  };
}

function audit(item) {
  const { id, bundles, plan: { config, report } } = item;
  const built = json(join(bundles, id + ".build.json"));
  const warnings = json(join(bundles, id + ".warnings.json"));
  const body = checkBodyMeshes(report.model, json(join(item.source, "model.meta.json")), built.renderers);
  const errors = [...body.errors];
  if (JSON.stringify(built.options ?? []) !== JSON.stringify(config.options.map(({ key, values }) => ({ key, values }))))
    errors.push("形象选项未完整写入模型");
  for (const option of config.options) {
    for (const [i, preset] of (option.presets ?? []).entries()) {
      for (const row of preset.rows ?? []) for (const { path, index } of row.targets) {
        const slot = built.optionSlots?.find(s => s.key === option.key && s.path === path && s.index === index);
        if (slot?.materials[i] !== row.name || slot.materials[option.values.indexOf(option.defaultValue)] !== row.original)
          errors.push("形象选项材质未绑定 " + option.key + "/" + path + "[" + index + "]");
      }
    }
  }
  for (const layer of config.effects.flatMap(e => e.layers).filter(l => l.optionKey))
    if (!built.optionLayers?.some(s => s.action === layer.action && s.optionKey === layer.optionKey &&
        s.optionValue === layer.optionValue && s.targets.length))
      errors.push("形象选项动画未绑定 " + layer.optionKey + "/" + layer.optionValue);
  if (built.appearance !== config.appearance.length || built.visibility !== config.visibility.length)
    errors.push("外观控制或显隐数不符");
  for (const expected of config.visibility) {
    const track = built.visibilityTracks?.find(t => t.path === expected.path);
    if (!track || typeof expected.initial !== "boolean" || expected.initial !== track.initial ||
        expected.changes.length !== track.changes.length || expected.changes.some((v, i) => {
          const key = track.changes[i];
          return key.action !== v.action || key.visible !== v.visible || Math.fround(key.time) !== Math.fround(v.time);
        })) errors.push("显隐轨道与计划不符 " + expected.path);
  }
  if (built.id !== id || built.layers.length !== config.layers.length ||
      (built.effects?.length ?? 0) !== config.effects.length) errors.push("构建层数或特效数不符");
  for (const action of config.actions) {
    if (!action.phases.some(p => p.expression)) continue;
    const phases = built.expressions?.[action.key];
    if (phases?.length !== action.phases.length || action.phases.some((p, i) => {
      const shapes = p.expression?.shapes ?? [];
      return Math.fround(p.start) !== Math.fround(phases[i].start) || phases[i].shapes.length !== shapes.length ||
        shapes.some((t, j) => t.shape !== phases[i].shapes[j]) ||
        phases[i].keys !== shapes.reduce((sum, t) => sum + t.keys.length, 0);
    })) errors.push("动作表情分段、通道或帧数不符 " + action.key);
  }
  for (const effect of config.effects) {
    const info = built.effects.find(e => e.name === effect.name);
    const original = report.effects.find(e => e.name === effect.name).summary;
    if (!info || (info.attachBone ?? "") !== (effect.attachBone ?? "") ||
        info.particles !== original.particleSystems || info.trails !== original.trailRenderers ||
        info.lines !== original.lineRenderers || info.layers !== effect.layers.length ||
        info.segments !== effect.segments.length) errors.push("特效检查不符 " + effect.name);
  }
  for (const m of built.materials)
    if (!m.shader || m.shader.includes("InternalErrorShader") || m.name.endsWith("_Fallback"))
      errors.push("材质未正确还原 " + m.name);
  const reviewFile = join(configuration, "源资源遗留项", id + ".json");
  const findings = effectFindings(config, built, warnings, existsSync(reviewFile) ? json(reviewFile) : null);
  const result = { ...built, body, ...findings, errors, ok: !errors.length };
  save(join(item.review, "build.json"), result);
  if (errors.length) throw new Error(errors.join("\n"));
  const count = layers => layers.reduce((sum, layer) => sum + layer.unbound.length, 0);
  return { materials: built.materials.length, renderers: built.renderers.length, warnings: findings.warnings.length,
    sourceGaps: count(findings.sourceGaps), sourceLegacy: count(findings.sourceLegacy),
    ...(findings.reviewRequired && { reviewRequired: true }) };
}

async function validate(item, archive, info, stage) {
  const { runtime, report } = await inspectInput([archive], stage, info, library);
  if (!report.ok) throw new Error(report.errors.join("\n"));
  const { spec } = item;
  const manifest = json(join(stage, "resources", "manifest.json"));
  if (manifest.version !== spec.version || manifest.native.packageId !== spec.packageId ||
      JSON.stringify(manifest.options ?? []) !== JSON.stringify(spec.options ?? []) ||
      manifest.name !== spec.name || manifest.persona !== spec.persona ||
      spec.actions.length !== manifest.actions.length || spec.actions.some(a =>
        !manifest.actions.some(v => v.key === a.key && v.name === a.name && v.description === a.description) ||
        !runtime.actions.some(v => v.key === a.key)) ||
      manifest.bodyType !== spec.bodyType || manifest.entrance !== spec.entrance ||
      JSON.stringify(manifest.idle?.variations ?? []) !== JSON.stringify(spec.idleVariations ?? []) ||
      manifest.native.modelSha256 !== report.modelSha256)
    throw new Error("归档的身份、动作或模型摘要不一致 " + item.id);
  const result = { ...report, archive: basename(archive), sha256: await sha(archive),
    version: manifest.version, actions: manifest.actions.map(a => a.key), inheritedActions: runtime.actions.length - manifest.actions.length };
  return { runtime, result };
}

async function publish(item, file, info, result) {
  const { id, archive, review } = item;
  mkdirSync(dirname(archive), { recursive: true });
  const incoming = archive + ".incoming";
  copyFileSync(file, incoming);
  if (await sha(incoming) !== result.sha256) throw new Error("发布复制校验失败 " + id);
  if (existsSync(archive) && await sha(archive) !== result.sha256) {
    const previous = mkdtempSync(join(item.dir, "previous-"));
    copyFileSync(archive, join(previous, basename(archive)));
  }
  renameSync(incoming, archive);
  copyFileSync(info, join(review, "model.info.json"));
}

async function packages(items, create) {
  if (!items.length) return;
  const root = mkdtempSync(join(cache, "review-"));
  const render = options.shots || options.scan;
  try {
    // Keep the verified ZIP separate from the source bundles used for the portrait.
    if (create) await renderBatch(player, root, items, { portraits: true });
    for (const [i, item] of items.entries()) {
      const stage = join(root, String(i));
      mkdirSync(stage, { recursive: true });
      if (create) {
        item.file = join(stage, item.id + ".zip");
        item.info = join(item.bundles, item.id + ".prefab.bundle.info.json");
        const { manifest, files } = item;
        files.set(manifest.portrait, join(stage, "portrait.png"));
        files.set(manifest.thumbnail, join(stage, "thumbnail.png"));
        await writeArchive(manifest, name => files.get(name), item.file);
      } else {
        item.file = item.archive;
        item.info = join(item.review, "model.info.json");
      }
      Object.assign(item, await validate(item, item.file, item.info, stage));
      if (!render) rmSync(join(stage, "resources"), { recursive: true, force: true, maxRetries: 3 });
    }
    const images = render ? await renderBatch(player, root, items, options) : [];
    for (const [i, item] of items.entries()) {
      const { result, inspection } = item;
      const receipt = join(inspection, "verify.json");
      if (options.shots) result.captures = images[i].captures;
      else if (existsSync(receipt)) {
        const prior = json(receipt);
        if (prior.sha256 === result.sha256) result.captures = prior.captures;
      }
      if (create) await publish(item, item.file, item.info, result);
      if (options.scan) {
        const scan = images[i].scan;
        save(join(inspection, "scan.json"), scan);
        console.log(item.id, "逐帧检查", scan.actions.reduce((n, a) => n + a.count, 0), "帧");
      }
      save(receipt, result);
      console.log(item.id, "PASS", item.stats ?? result.sha256);
    }
  } finally {
    rmSync(root, { recursive: true, force: true, maxRetries: 3 });
  }
}

function plan(item) {
  const directory = options.controls ?? (item.spec.controlsVersion && join(work, "控制数据", item.spec.controlsVersion));
  const controls = directory ? join(resolve(directory), basename(item.source), "Events") : undefined;
  const data = characterPlan(item.spec, item.source, item.bundles, controls);
  if (command === "pack") {
    const previous = join(item.dir, "built-config.json");
    if (!existsSync(previous) || JSON.stringify(json(previous)) !== JSON.stringify(data.config))
      throw new Error("无匹配的 Unity 构建，请重新执行 build " + item.id);
  }
  save(item.config, data.config);
  save(join(item.review, "plan.json"), data.report);
  console.log(item.id, data.report.stats);
  return data;
}

mkdirSync(cache, { recursive: true });
if (command === "extract" || command === "build")
  await extract(jobs.filter(item => !existsSync(item.source)));
for (const item of jobs) {
  mkdirSync(item.dir, { recursive: true });
  if (command !== "extract" && !item.spec.actions) {
    const slots = command === "verify" ? json(join(item.review, "plan.json")).actions.map(a => a.key)
      : displaySlots(json(join(item.source, "Controllers", "Manekin.json")).display);
    item.spec.actions = slots.map(key => key === "entrance"
      ? { key, name: "编队展示", description: "播放编队展示动作。" }
      : { key, name: "休闲待机 " + key.slice(5), description: "播放角色的待机动作 " + key.slice(5) + "。" });
    if (slots.includes("entrance")) item.spec.entrance = "entrance";
    item.spec.idleVariations ??= slots.filter(key => key.startsWith("show-"));
  }
  if (command === "extract") {
    const source = json(join(item.source, "integrity.json"));
    if (source.ok !== true || source.id !== item.id || source.errors.length) throw new Error(item.id + " 提取检查未通过");
    console.log(item.id, "PASS", source.stats.animations, "段动画");
  } else if (command !== "verify") item.plan = plan(item);
}
// Share the verified built-in clips only inside this invocation. Check every ZIP independently.
const library = ["verify", "build", "pack"].includes(command) ? await loadBodyLibrary(bodyRoot) : undefined;
if (command === "verify") await packages(jobs, false);
if (command === "build" || command === "pack") {
  if (!existsSync(player)) {
    if (options.player || process.env.KATARUNE_AVATAR_PLAYER) throw new Error("找不到指定的开发 Player。");
    await run(process.execPath, ["scripts/build-windows-avatar.mjs", "--development"]);
  }
  const failures = [], ready = [];
  if (command === "build") {
    if (jobs.some(j => j.config.includes(";"))) throw new Error("Unity 批量构建配置路径不能包含分号。");
    for (const { dir, bundles, id } of jobs) {
      rmSync(join(dir, "built-config.json"), { force: true });
      for (const suffix of [".build.json", ".warnings.json"]) rmSync(join(bundles, id + suffix), { force: true });
    }
    try {
      await editor("OriginalAvatarBuilder.BuildBatch", join(cache, "unity.log"),
        { KATARUNE_ORIGINAL_CONFIGS: jobs.map(j => j.config).join(";") });
    } catch (error) {
      failures.push(error);
    }
  }
  for (const item of jobs) {
    try {
      if (command === "build") {
        if (![".build.json", ".warnings.json"].every(s => existsSync(join(item.bundles, item.id + s)))) {
          const log = join(cache, "unity.log");
          const reason = existsSync(log) && readFileSync(log, "utf8").split(/\r?\n/)
            .find(line => line.startsWith("ORIGINAL_FAILED " + item.id + " "));
          throw new Error(reason || "Unity 未完成构建 " + item.id);
        }
        copyFileSync(item.config, join(item.dir, "built-config.json"));
      }
      const stats = audit(item);
      const controls = options.controls ?? (item.spec.controlsVersion && join(work, "控制数据", item.spec.controlsVersion));
      const npc = [controls && join(resolve(controls), basename(item.source)), item.source]
        .filter(Boolean).map(dir => join(dir, "Controllers", "Npc.json")).find(file => existsSync(file));
      const built = await originalPackage(item.bundles, bodyRoot, item.spec, library, npc && json(npc));
      if (built.manifest.native.interactiveActions?.length) {
        if (npc) console.log(item.id, "NPC 互动过渡", Object.keys(built.manifest.native.interactionTimings).length, "项");
        else console.warn(item.id, "缺少 Controllers/Npc.json，互动动作沿用默认过渡。可用 --controls-only 补提。");
      }
      ready.push({ ...item, stats, ...built });
    } catch (error) {
      console.error(item.id, error.message);
      failures.push(error);
    }
  }
  await packages(ready, true);
  if (failures.length) throw new AggregateError(failures, "部分构建未通过，请检查各角色报告与 Unity 日志。");
}

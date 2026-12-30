import { spawn } from "node:child_process";
import { once } from "node:events";
import { mkdir, open, readFile, rename, writeFile } from "node:fs/promises";
import { dirname, join } from "node:path";
import { readImageHeader } from "../src/main/characters/packageArchive.ts";
import { json } from "./character-plan.mjs";

const rate = 30, width = 352, height = 320;

export function previewMotions(actions, runtime, scan, only) {
  const selected = only ? actions.filter(a => a.key === only) : actions;
  if (!selected.length || (only && selected.length !== 1)) throw new Error("找不到唯一的复查动作 " + (only ?? ""));
  return selected.map(action => {
    const { key, duration } = action;
    const id = runtime.actions.find(a => a.key === key)?.id;
    if (!id || !(duration > 0) || (scan && duration > 30)) throw new Error("动作缺失或超出复查范围 " + key);
    const loop = action.phases.find(p => p.name === "TeamConfig_Loop");
    const time = loop ? loop.start + loop.length * .5 : duration * .5;
    const still = Math.max(1, Math.min(30 * rate, Math.round(time * rate)));
    return { key, id, still, count: scan ? Math.min(30 * rate, Math.ceil(duration * rate) + 8) : still };
  });
}

async function picture(file, w, h) {
  const handle = await open(file, "r");
  try {
    const { buffer, bytesRead } = await handle.read({ buffer: Buffer.alloc(24) });
    const image = readImageHeader(buffer.subarray(0, bytesRead));
    if (image.mime !== "image/png" || image.width !== w || image.height !== h)
      throw new Error("预览图像格式或尺寸不符。");
  } finally { await handle.close(); }
}

function previewOptions(item, report) {
  const { runtime, spec } = item;
  return (spec.options ?? []).flatMap(o => {
    const control = report.events.find(e => e.evidence?.option === o.key);
    const key = control?.handling === "option-layer" && control.occurrences[0]?.action;
    const action = key && report.actions.find(a => a.key === key);
    const motion = action ? runtime.actions.find(a => a.key === key).id : undefined;
    const frame = action ? Math.max(1, Math.round(rate * action.phases[0].duration / 2)) : rate;
    const view = motion ? "detail" : o.type === "boolean" ? "closeup" : "fullbody";
    const choices = o.type === "boolean" ? [!o.default] : o.choices.map(c => c.value).filter(v => v !== o.default);
    return choices.map(value => ({ key: o.key, value, motion, frame, view,
      values: runtime.options.map(v => v.key === o.key ? { key: o.key, value: String(value) } : v) }));
  });
}

async function collect(folder, item, { motions, options }, { portraits, shots, scan }) {
  if (portraits) {
    await picture(join(folder, "portrait.png"), 768, 1024);
    await picture(join(folder, "thumbnail.png"), 384, 384);
  }
  const result = {};
  if (shots) {
    const dest = join(item.inspection, "预览");
    await mkdir(dest, { recursive: true });
    const views = [
      ["face", "face", "closeup", 43], ["body", "body", "fullbody", 44], ["desktop", "desktop", "center", 42],
      ...motions.map((m, i) => [String(i), m.key, "fullbody", m.still]),
      ...options.flatMap((o, i) => ["before", "after", "reset"].map((state, n) =>
        ["option-" + i + "-" + state, ["option", o.key, o.value, state].join("-"), o.view, o.frame + n])),
    ];
    result.captures = [];
    for (const [source, key, view, frames] of views) {
      const from = join(folder, source + ".png");
      const file = key + ".png";
      await picture(from, 960, 880);
      await rename(from, join(dest, file));
      result.captures.push({ file, width: 960, height: 880, mode: key === "desktop" ? "desktop" : "immersive",
        view, delay: frames / rate, frames });
    }
  }
  if (scan) {
    const dest = join(item.inspection, "逐帧");
    await mkdir(dest, { recursive: true });
    const actions = [];
    for (const [i, { key, count }] of motions.entries()) {
      const record = json(join(folder, i + ".json"));
      if (record.count !== count) throw new Error("逐帧复查帧数不符 " + key);
      const peak = {};
      for (const metric of ["delta", "reversal"]) {
        const { frame, changed, files } = record[metric];
        if (!Number.isInteger(frame) || frame < 2 || frame > count || files !== (frame === count ? 2 : 3) ||
            !Number.isInteger(changed) || changed < 0 || changed > width * height)
          throw new Error("逐帧复查记录无效 " + key);
        const names = [];
        for (let j = 0; j < files; j++) {
          const source = join(folder, [i, metric, j].join("-") + ".png");
          const name = [key, metric, j].join("-") + ".png";
          await picture(source, width, height);
          await rename(source, join(dest, name));
          names.push(name);
        }
        peak[metric] = { frame, value: changed / (width * height), files: names };
      }
      actions.push({ key, count, peak });
    }
    result.scan = { sha256: item.result.sha256, rate, width, height, actions };
  }
  return result;
}

// One windowless Player per batch. Each ZIP is loaded once, one action clock feeds
// both the high-resolution still and the low-resolution frame scan.
export async function renderBatch(player, root, items, flags) {
  if (!items.length) return [];
  const { portraits = false, shots = false, scan = false } = flags;
  const plan = { portraits, shots, scan, items: [] };
  for (const [i, item] of items.entries()) {
    const { runtime } = item;
    const folder = join(root, String(i));
    await mkdir(folder, { recursive: true });
    await writeFile(join(folder, "package.json"), JSON.stringify({
      ...runtime, entrance: undefined, idle: { base: runtime.idle.base, variations: [] },
    }));
    const report = shots || scan ? json(join(item.review, "plan.json")) : null;
    const motions = report ? previewMotions(report.actions, runtime, scan, flags.action) : [];
    const standby = (report ?? item.plan?.report)?.visibility?.map(({ path, initial }) => ({ path, initial })) ?? [];
    if (standby.some(s => typeof s.initial !== "boolean")) throw new Error("请先更新展示显隐计划 " + item.id);
    plan.items.push({ motions, standby, options: shots && !flags.action ? previewOptions(item, report) : [] });
  }
  const file = join(root, "batch.json");
  const log = join(root, "render.log");
  await writeFile(file, JSON.stringify(plan));
  const start = performance.now();
  const child = spawn(player, [
    "-batchmode", "-job-worker-count", "2", "-force-d3d11", "-screen-fullscreen", "0", "--opaque-window",
    "-screen-width", "960", "-screen-height", "880", "-logFile", log,
    "--exit-on-error", "--exit-after-capture", "--screenshot", join(root, "single.png"),
  ], { cwd: dirname(player), windowsHide: true, stdio: "ignore", timeout: 90000 + 180000 * items.length,
    env: { ...process.env, KATARUNE_AVATAR_PIPE: "", KATARUNE_AVATAR_CONNECTION: "", KATARUNE_SPEECH_CAPTURE: "",
      KATARUNE_CHARACTER_PACKAGE: join(root, "0", "package.json"), KATARUNE_CAPTURE_BATCH: file,
      KATARUNE_CAPTURE_VIEW: "fullbody", KATARUNE_PACK_IMAGES: "0", KATARUNE_CAPTURE_SERIES: "0",
      KATARUNE_AVATAR_VIDEO: JSON.stringify({ postProcessing: true }) } });
  console.log("批量渲染", items.length, "个角色", plan.items.reduce((n, x) => n + x.motions.length, 0), "个动作");
  const [exit] = await once(child, "close");
  const contents = await readFile(log, "utf8");
  const errors = contents.split(/\r?\n/).filter(s => /Exception:|Shader error in |Failed to load AssetBundle|is not supported on this GPU|SetVertexData\(\) with out-of-bounds|abnormal mesh bounds/.test(s));
  const completed = [...contents.matchAll(/KATARUNE_BATCH_ITEM index=(\d+) allocated=(\d+)/g)];
  if (!completed.length && contents.includes("KATARUNE_CAPTURE view="))
    throw new Error("此 Player 只支持单张预览，请先运行 npm run build:avatar:dev。");
  if (exit !== 0 || errors.length || completed.length !== items.length ||
      completed.some((match, i) => +match[1] !== i) || !contents.includes("KATARUNE_BATCH_COMPLETE items=" + items.length))
    throw new Error("批量渲染失败，请检查或重建开发 Player。已完成 " + completed.length + "/" + items.length +
      "，退出码 " + exit + "。" + errors.slice(0, 3).join(" "));
  for (const [i, item] of plan.items.entries()) {
    if (item.standby.length && !contents.includes("KATARUNE_BATCH_VISIBILITY index=" + i + " renderers=" + item.standby.length))
      throw new Error("缺少待机显隐检查结果，请重建开发 Player：" + items[i].id);
  }
  console.log("渲染用时", ((performance.now() - start) / 1000).toFixed(1), "秒");
  const results = [];
  for (const [i, item] of items.entries())
    results.push(await collect(join(root, String(i)), item, plan.items[i], plan));
  return results;
}

import { spawn } from "node:child_process";
import { once } from "node:events";
import { readFile, stat } from "node:fs/promises";
import { join, resolve } from "node:path";
import { z } from "zod";
import { buildBodyCatalog } from "./body-types.mjs";
import { nativeRosterSchema } from "../src/main/characters/nativeRoster.ts";
import { loadNativeCharacter, prefabId } from "./native-character.mjs";
import { packageAnimationFiles, packageAudioFiles, packageCameraFiles, packageSubtitleFiles } from "../src/shared/characterPackages.ts";

const prefabs = process.argv[2] === "--prefabs";
const ids = prefabs ? process.argv.slice(3).map(id => prefabId.parse(id)) : [];
if (prefabs && !ids.length) ids.push("default");
const args = process.argv.slice(2);
const inspect = !prefabs && args.includes("--inspect");
if (inspect) args.splice(args.indexOf("--inspect"), 1);
const option = args.indexOf("--tracks");
if (inspect && option >= 0) throw new Error("骨架检查直接读取原片，无需指定 --tracks。");
const tracks = option < 0 ? "auto" : args[option + 1];
if (!["auto", "all", "body"].includes(tracks)) throw new Error("--tracks 请选择 auto、all 或 body。");
if (option >= 0) args.splice(option, 2);
if (!prefabs && (args.length > 1 || args[0]?.startsWith("--")))
  throw new Error("用法：npm run build:characters -- [素材目录] [--tracks auto|all|body 或 --inspect]");
const source = args[0] ?? process.env.KATARUNE_CHARACTER_SOURCE;
if (!prefabs && (!source || !(await stat(source)).isDirectory())) throw new Error("请指定包含人物模型和通用动画的目录。");
if (!prefabs && !inspect) {
  const roster = nativeRosterSchema.parse(JSON.parse(await readFile(join(source, "nativeRoster.json"), "utf8")));
  ids.push(...roster.map(row => row.id));
}
const output = resolve(inspect ? ".test-dist/native-rigs" : prefabs ? ".test-dist/character-prefabs" : ".test-dist/native-characters");
const builder = prefabs ? "CharacterPrefabBuilder" : "NativeCharacterBuilder";
const project = resolve("unity/KataruneAvatar");
const versions = await readFile(join(project, "ProjectSettings/ProjectVersion.txt"), "utf8");
const version = versions.match(/^m_EditorVersion: (.+)$/m)?.[1].trim();
if (!version) throw new Error("未找到项目的 Unity 版本。");
const child = spawn("unity", ["run", project, "--editor-version", version, "--timeout", "1800", "--", "-job-worker-count", "3",
  "-executeMethod", `Katarune.Avatar.Editor.${builder}.${inspect ? "InspectRigs" : "Build"}`, ...(prefabs ? [] : ["--tracks", tracks])], {
  env: { ...process.env, KATARUNE_CHARACTER_OUTPUT: output,
    ...(prefabs ? { KATARUNE_PREFABS: ids.join(",") } : { KATARUNE_CHARACTER_SOURCE: resolve(source) }) },
  stdio: "inherit", windowsHide: true,
});
const [code] = await once(child, "exit");
if (code !== 0) throw new Error(`Unity 人物包构建失败 (${code})`);
if (inspect) {
  const model = z.string().min(1);
  const count = z.int().nonnegative();
  const report = z.array(z.union([
    z.object({ model, error: z.string().min(1) }),
    z.object({ model, matched: count, period: z.number().nonnegative() }),
  ])).min(1).parse(JSON.parse(await readFile(join(output, "rigs.json"), "utf8")));
  for (const rig of report) {
    if (rig.error) {
      console.error(rig.model, "骨架检查失败", rig.error);
      process.exitCode = 1;
    } else {
      console.log(rig.model, "匹配辅助骨骼", rig.matched, "待机周期", rig.period, "秒");
    }
  }
} else {
  if (!prefabs) {
    await buildBodyCatalog(output);
    console.log("体型库已输出到构建目录，可用 npm run body:update 单独安装。");
  }
  for (const id of ids) {
    if (prefabs) {
      const model = join(output, id + ".prefab.bundle");
      if (!(await stat(model)).size) throw new Error("缺少人物 Prefab 资源。");
      console.log(id + ".prefab.bundle");
      continue;
    }
    const pkg = await loadNativeCharacter(id);
    const files = [pkg.model, ...packageAnimationFiles(pkg), ...packageAudioFiles(pkg),
      ...packageCameraFiles(pkg), ...packageSubtitleFiles(pkg)];
    await Promise.all(files.map(async path => {
      const file = await stat(path);
      if (!file.isFile() || !file.size) throw new Error("缺少有效的人物资源文件。");
    }));
    console.log(`${id} · ${pkg.actions.length} 个动作 · npm run dev:movement -- ${id}`);
  }
}

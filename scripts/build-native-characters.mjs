import { spawn } from "node:child_process";
import { once } from "node:events";
import { readFile, stat } from "node:fs/promises";
import { join, resolve } from "node:path";
import { loadNativeCharacter, loadPrefabCharacter, prefabId } from "./native-character.mjs";

const prefabs = process.argv[2] === "--prefabs";
const ids = prefabs ? process.argv.slice(3).map(id => prefabId.parse(id)) : ["marionette", "columbina", "klee"];
if (!ids.length) ids.push("default");
const source = process.argv[2] ?? process.env.KATARUNE_CHARACTER_SOURCE;
if (!prefabs && (!source || !(await stat(source)).isDirectory())) throw new Error("请指定包含人物模型和通用动画的目录。");
const output = resolve(prefabs ? ".test-dist/character-prefabs" : ".test-dist/native-characters");
const builder = prefabs ? "CharacterPrefabBuilder" : "NativeCharacterBuilder";
const project = resolve("unity/KataruneAvatar");
const versions = await readFile(join(project, "ProjectSettings/ProjectVersion.txt"), "utf8");
const version = versions.match(/^m_EditorVersion: (.+)$/m)?.[1].trim();
if (!version) throw new Error("未找到项目的 Unity 版本。");
const child = spawn("unity", ["run", project, "--editor-version", version, "--timeout", "900", "--",
  "-executeMethod", `Katarune.Avatar.Editor.${builder}.Build`], {
  env: { ...process.env, KATARUNE_CHARACTER_OUTPUT: output,
    ...(prefabs ? { KATARUNE_PREFABS: ids.join(",") } : { KATARUNE_CHARACTER_SOURCE: resolve(source) }) },
  stdio: "inherit", windowsHide: true,
});
const [code] = await once(child, "exit");
if (code !== 0) throw new Error(`Unity 人物包构建失败 (${code})`);
for (const id of ids) {
  const pkg = prefabs ? await loadPrefabCharacter(id) : await loadNativeCharacter(id);
  await Promise.all([pkg.model, ...pkg.actions.map(a => a.playback.motion)].map(path => stat(path)));
  console.log(`${id} · ${pkg.actions.length} 个动作 · npm run dev:movement -- ${prefabs ? "prefab:" : ""}${id}`);
}

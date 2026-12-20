import { createHash, randomUUID } from "node:crypto";
import { constants, existsSync } from "node:fs";
import { copyFile, lstat, mkdir, readFile, rename, rm, writeFile } from "node:fs/promises";
import { join, resolve } from "node:path";
import { pathToFileURL } from "node:url";
import { z } from "zod";
import { bodyTypeSchema, bodyProfileSchema } from "../src/shared/characterPackages.ts";
import { bodyCatalogSchema, readBodyCatalog } from "../src/main/characters/bodyLibrary.ts";
import { hashFile, parseUniqueJson } from "../src/main/characters/packageArchive.ts";

export const bodyRoot = resolve("resources/characters/body-types");
const types = bodyTypeSchema.options;
const sha = file => hashFile(file, new AbortController().signal);

const built = z.object({
  id: z.enum(["Girl", "Loli", "Lady"]),
  body: z.object({
    standingRootY: z.number(), height: z.number(), radius: z.number(),
    walk: bodyProfileSchema.shape.walk.unwrap(), gaits: bodyProfileSchema.shape.gaits.unwrap(),
  }),
  actions: z.array(z.object({
    key: z.string().regex(/^[a-z]+(-[a-z]+)*$/),
    playback: z.object({ kind: z.enum(["loop", "oneShot"]), motion: z.string(), blendSeconds: z.number() }),
  })).max(256),
});

// UUIDv5 for slots that never had a built-in id. Rebuilding a bundle must
// not change the program's identity for a walk or a turn.
export function slotId(type, key) {
  const bytes = createHash("sha1").update(Buffer.from("bb0404582fba44719841505f51c2835f", "hex"))
    .update(type + "/" + key).digest();
  bytes[6] = (bytes[6] & 15) | 80;
  bytes[8] = (bytes[8] & 63) | 128;
  return [bytes.subarray(0, 4), bytes.subarray(4, 6), bytes.subarray(6, 8),
    bytes.subarray(8, 10), bytes.subarray(10, 16)].map(x => x.toString("hex")).join("-");
}

export async function buildBodyCatalog(source) {
  const stock = join(bodyRoot, "stock");
  const original = (await readBodyCatalog(stock)).profiles[0];
  const meta = new Map(original.actions.map(a => [a.key, a]));
  const profiles = [];
  for (const bodyType of types) {
    const type = bodyType[0].toUpperCase() + bodyType.slice(1);
    const data = built.parse(JSON.parse(await readFile(join(source, type + ".json"), "utf8")));
    if (data.id !== type) throw new Error("体型标识不一致");
    const actions = [];
    for (const { key, playback } of data.actions) {
      if (playback.motion !== bodyType + "/" + key + ".bundle") throw new Error("体型片段路径无效");
      const label = meta.get(key);
      actions.push({
        id: (bodyType === "girl" && label?.id) || slotId(bodyType, key),
        key, name: label?.name ?? key, description: label?.description ?? key,
        playback: { ...playback, layer: "body" },
        sha256: await sha(join(source, playback.motion)),
      });
    }
    if (bodyType === "girl") {
      // Retain the desktop's authored seats, crouches and mirrored stops.
      for (const action of original.actions) {
        if (actions.some(a => a.key === action.key)) continue;
        const motion = "desktop/" + action.key + ".bundle";
        await mkdir(join(source, "desktop"), { recursive: true });
        await copyFile(join(stock, action.playback.motion), join(source, motion));
        actions.push({ ...action, playback: { ...action.playback, motion } });
      }
    }
    profiles.push({ bodyType, body: data.body, actions });
  }
  const catalog = bodyCatalogSchema.parse({ formatVersion: 1, version: "1.0.0", platform: "StandaloneWindows64", profiles });
  await writeFile(join(source, "manifest.json"), JSON.stringify(catalog, null, 2) + "\n");
}

// Copy only verified references from an offline catalog, then atomically switch
// the index. Already-open Players may continue using the previous files.
export async function installBodyCatalog(source, destination = bodyRoot) {
  if (!existsSync(join(source, "manifest.json")) && existsSync(join(source, "current/manifest.json")))
    source = join(source, "current");
  const catalog = await readBodyCatalog(source);
  const target = join(destination, "current");
  if (catalog.profiles.length !== types.length) throw new Error("基础动作更新须包含全部体型。");
  for (const dir of [destination, target, join(target, "clips")]) {
    await mkdir(dir, { recursive: true });
    if (!(await lstat(dir)).isDirectory()) throw new Error("更新位置不能是链接。");
  }
  const previous = [target, join(destination, "stock")].map(dir => join(dir, "manifest.json")).find(existsSync);
  if (previous) {
    const installed = bodyCatalogSchema.parse(parseUniqueJson(await readFile(previous, "utf8")));
    for (const profile of installed.profiles) {
      const next = catalog.profiles.find(p => p.bodyType === profile.bodyType);
      for (const { key, id, playback } of profile.actions) {
        if (!next?.actions.some(a => a.key === key && a.id === id && a.playback.kind === playback.kind))
          throw new Error("更新不能移除现有动作或改变标识和播放类型：" + profile.bodyType + "/" + key);
      }
    }
  }
  for (const { actions } of catalog.profiles) for (const action of actions) {
    const motion = "clips/" + action.sha256 + ".bundle";
    const file = join(target, motion);
    if (existsSync(file) && !(await lstat(file)).isFile()) throw new Error("动作更新位置无效。");
    if (!existsSync(file) || await sha(file) !== action.sha256) {
      const pending = join(target, "clips", randomUUID() + ".tmp");
      try {
        await copyFile(join(source, action.playback.motion), pending, constants.COPYFILE_EXCL);
        if (await sha(pending) !== action.sha256) throw new Error("更新校验失败：" + action.key);
        await rename(pending, file);
      } finally { await rm(pending, { force: true }); }
    }
    action.playback.motion = motion;
  }
  const temporary = join(target, randomUUID() + ".tmp");
  try {
    await writeFile(temporary, JSON.stringify(catalog, null, 2) + "\n", { flag: "wx" });
    await rename(temporary, join(target, "manifest.json"));
  } finally { await rm(temporary, { force: true }); }
  console.log("已安装基础动作", catalog.profiles.map(p => p.bodyType + " " + p.actions.length).join(" · "));
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  if (!process.argv[2]) throw new Error("请指定已构建的体型动作目录，可选指定目标 body-types 目录。");
  await installBodyCatalog(resolve(process.argv[2]), process.argv[3] ? resolve(process.argv[3]) : bodyRoot);
}

import { readFile } from "node:fs/promises";
import { z } from "zod";
import { loadBodyLibrary } from "../src/main/characters/bodyLibrary.ts";
import { dirname, join } from "node:path";
import { createRuntimeCharacterPackage } from "../src/main/characters/runtimeCharacterPackage.ts";
import { parsePackageManifest } from "../src/main/characters/packageArchive.ts";

export async function loadDefaultRuntimePackage(root, library) {
  const [manifestJson, idsJson] = await Promise.all([
    readFile(join(root, "manifest.json"), "utf8"),
    readFile(join(root, "action-ids.json"), "utf8"),
  ]);
  const manifest = parsePackageManifest(manifestJson);
  const actionIds = z.record(z.string(), z.uuid()).parse(JSON.parse(idsJson));
  if (Object.keys(actionIds).length !== manifest.actions.length || new Set(Object.values(actionIds)).size !== manifest.actions.length ||
      manifest.actions.some(a => !actionIds[a.key])) throw new Error("默认包动作 ID 清单无效。");
  const actions = manifest.actions.map(action => ({ ...action, id: actionIds[action.key] }));
  const runtime = createRuntimeCharacterPackage(
    { id: "builtin:default", manifest, actions },
    file => join(root, file),
    library ?? await loadBodyLibrary(join(dirname(root), "body-types")),
  );
  return { runtime, actionIds: Object.fromEntries(runtime.actions.map(a => [a.key, a.id])) };
}

import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { join } from "node:path";
import { loadDefaultRuntimePackage } from "../scripts/load-default-package.mjs";
import { resolvePlayback } from "../src/main/characters/runtimeCharacterPackage.ts";
import { parseActionPackManifest } from "../src/main/characters/packageArchive.ts";

export { loadDefaultRuntimePackage };

// Add the shared dance fixtures to the default character selection.
export async function loadInteractionFixture(root) {
  const { runtime, actionIds } = await loadDefaultRuntimePackage(root);
  const pack = join(root, "../../shared-actions");
  const data = parseActionPackManifest(await readFile(join(pack, "manifest.json"), "utf8"));
  for (const action of data.actions) {
    const id = actionIds[action.key] = randomUUID();
    runtime.actions.push({ ...action, id, playback: resolvePlayback(action.playback, path => join(pack, path)) });
    runtime.aiWhitelist.actions.push(action.key);
  }
  return { runtime, actionIds };
}

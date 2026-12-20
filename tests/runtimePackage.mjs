import { randomUUID } from "node:crypto";
import { readFile } from "node:fs/promises";
import { dirname, join } from "node:path";
import { loadDefaultRuntimePackage } from "../scripts/load-default-package.mjs";
import { readBodyCatalog } from "../src/main/characters/bodyLibrary.ts";
import { resolvePlayback } from "../src/main/characters/runtimeCharacterPackage.ts";
import { parseActionPackManifest } from "../src/main/characters/packageArchive.ts";

export { loadDefaultRuntimePackage };

// Fixture with all three packs explicitly granted. Preserve author keys in
// tests that exercise the old 68 clip corpus and its measured phase timings.
// CharacterPackageService and withSharedActions test the real UUID namespace.
export async function loadInteractionFixture(root, stock = false) {
  let library;
  if (stock) {
    const folder = join(dirname(root), "body-types/stock");
    const { profiles } = await readBodyCatalog(folder);
    library = { root: folder, profiles: new Map(profiles.map(p => [p.bodyType, p])) };
  }
  const { runtime, actionIds } = await loadDefaultRuntimePackage(root, library);
  for (const name of ["daily", "interaction", "dance"]) {
    const pack = join(root, "../../shared-actions", name);
    const data = parseActionPackManifest(await readFile(join(pack, "manifest.json"), "utf8"));
    for (const action of data.actions) {
      const id = actionIds[action.key] = randomUUID();
      runtime.actions.push({ ...action, id, playback: resolvePlayback(action.playback, path => join(pack, path)) });
      runtime.aiWhitelist.actions.push(action.key);
    }
  }
  return { runtime, actionIds };
}

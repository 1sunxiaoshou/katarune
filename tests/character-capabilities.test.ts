import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { characterPackageManifestSchema } from "../src/shared/characterPackages";
import { createRuntimeCharacterPackage } from "../src/main/characters/runtimeCharacterPackage";

const base = characterPackageManifestSchema.parse(JSON.parse(
  readFileSync("resources/characters/default-package/manifest.json", "utf8")));
const expression = { key: "shy", name: "害羞", description: "受到表扬", source: "Shy" };
const empty = { actions: [], expressions: [] };

describe("character AI whitelist", () => {
  it("defaults to no AI access, including when only expression definitions exist", () => {
    for (const aiWhitelist of [undefined, {}, empty]) {
      const manifest = characterPackageManifestSchema.parse({ ...base, expressions: [expression], aiWhitelist });
      expect(manifest.aiWhitelist).toEqual(empty);
      expect(manifest.expressions).toEqual([expression]);
    }
  });

  it("derives playable actions from the catalog and retains expression grants", () => {
    const expressions = [expression, { ...expression, key: "greet", source: "Happy" }];
    const aiWhitelist = { actions: ["greet", "sad-water"], expressions: ["shy"] };
    const manifest = characterPackageManifestSchema.parse({
      ...base, body: undefined, bodyType: undefined, expressions, aiWhitelist,
      actions: [...base.actions,
        { key: "greet", name: "问候", description: "问候", playback: { kind: "oneShot", motion: "greet.bundle" } },
        { key: "sad-water", name: "演出", description: "演出", playback: { kind: "performance", motion: "dance.vrma" } },
      ],
    });
    const actions = manifest.actions.map((a, id) => ({ ...a, id: String(id) }));
    const runtime = createRuntimeCharacterPackage({ id: "builtin:default", manifest, actions }, file => file);
    expect(runtime.aiWhitelist).toEqual({ actions: actions.map(a => a.key), expressions: ["shy"] });
    expect(runtime.expressions).toEqual(expressions);
    expect(runtime.actions).toHaveLength(manifest.actions.length);
  });

  it("rejects old fields, duplicate and unknown keys, idle grants and invalid definitions", () => {
    for (const invalid of [
      { capabilities: empty },
      ...[["greet", "greet"], ["missing"], ["idle"], ["idle-variation-01"]].map(actions => ({ aiWhitelist: { actions } })),
      ...[["shy", "shy"], ["missing"], ["neutral"]].map(expressions => ({ aiWhitelist: { expressions } })),
      { expressions: [expression, expression] },
      ...[{ key: "neutral" }, { source: "" }, { allowAi: true }, { allowAi: false }, { weight: 75 }].map(fields =>
        ({ expressions: [{ ...expression, ...fields }] })),
    ]) expect(characterPackageManifestSchema.safeParse({ ...base, expressions: [expression], aiWhitelist: {}, ...invalid }).success).toBe(false);
  });
});

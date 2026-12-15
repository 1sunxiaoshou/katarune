import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { characterPackageManifestSchema } from "../src/shared/characterPackages";
import { createRuntimeCharacterPackage } from "../src/main/characters/runtimeCharacterPackage";

const base = characterPackageManifestSchema.parse(JSON.parse(
  readFileSync("resources/characters/default-package/manifest.json", "utf8")));
const expression = { key: "shy", name: "害羞", description: "受到表扬", source: "Shy" };
const capabilities = { actions: ["greet", "sad-water"], expressions: [expression] };

describe("character capability declarations", () => {
  it("keeps an explicit empty list distinct from legacy v3 and denies new expressions by default", () => {
    for (const policy of [undefined, { actions: [], expressions: [] }, capabilities]) {
      const manifest = characterPackageManifestSchema.parse({ ...base, capabilities: policy });
      const actions = manifest.actions.map((a, id) => ({ ...a, id: String(id) }));
      const runtime = createRuntimeCharacterPackage({ id: "builtin:default", manifest, actions }, file => file);
      expect(!!runtime.useCapabilities).toBe(!!policy);
      expect(runtime.capabilities?.actions).toEqual(policy?.actions);
      if (policy === capabilities) expect(runtime.capabilities?.expressions[0]?.allowAi).toBe(false);
    }
  });

  it("rejects ambiguous, missing or idle grants and invalid expression definitions", () => {
    for (const invalid of [
      ...[["greet", "greet"], ["nonexistent"], ["idle"], ["idle-variation-01"]].map(actions => ({ ...capabilities, actions })),
      { ...capabilities, expressions: [expression, expression] },
      ...[{ key: "neutral" }, { source: "" }, { allowAi: "yes" }, { weight: 75 }].map(fields =>
        ({ ...capabilities, expressions: [{ ...expression, ...fields }] })),
    ]) expect(characterPackageManifestSchema.safeParse({ ...base, capabilities: invalid }).success).toBe(false);
  });
});

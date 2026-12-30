import { randomUUID } from "node:crypto";
import { execFile } from "node:child_process";
import { copyFile, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { promisify } from "node:util";
import { describe, expect, it } from "vitest";
import { bodyActionUsage, bodyClips, loadBodyLibrary, readBodyCatalog, type BodyLibrary } from "../src/main/characters/bodyLibrary";
import { createRuntimeCharacterPackage, withSharedActions } from "../src/main/characters/runtimeCharacterPackage";
import { bodyTypeSchema, characterPackageManifestSchema } from "../src/shared/characterPackages";

const root = resolve("resources/characters/body-types");
const catalog = await readBodyCatalog(root);
const girl = catalog.profiles.find(p => p.bodyType === "girl")!;
const library: BodyLibrary = {
  root, profiles: new Map([["girl", girl]]),
  bundleHashes: new Map(girl.actions.flatMap(bodyClips).map(clip => [clip.file, clip.sha256])),
};
const minimal = {
  formatVersion: 4, name: "基础形象", version: "1.0.0", model: "avatar.vrm", portrait: "portrait.png",
  bodyType: "girl", actions: [],
};

function assemble(fields: Record<string, unknown>, source = library) {
  const manifest = characterPackageManifestSchema.parse({ ...minimal, ...fields });
  const actions = manifest.actions.map(a => ({ ...a, id: randomUUID() }));
  return createRuntimeCharacterPackage({ id: randomUUID(), manifest, actions }, path => "own/" + path, source);
}

describe("application body library", () => {
  it("assigns the Girl library to untyped VRMs without replacing their calibration", () => {
    const body = { ...girl.body, height: 1.48 };
    const runtime = assemble({ bodyType: undefined, body: { height: body.height, radius: body.radius, standingRootY: body.standingRootY } });
    expect(runtime.bodyType).toBe("girl");
    expect(runtime.body).toEqual(body);
    expect(runtime.programActionIds).toEqual(girl.actions.filter(a => bodyActionUsage(a) === "control").map(a => a.id));
    expect(runtime.idle.base).toBe(girl.actions.find(a => a.key === "idle")!.id);
  });

  it("merges native floor calibration without changing shared gait data", () => {
    const before = structuredClone(girl.body);
    const native = {
      packageId: randomUUID(), platform: "StandaloneWindows64", modelSha256: "1".repeat(64),
      standingRootY: .037,
    };
    const runtime = assemble({ model: "avatar/model.prefab.bundle", native });
    expect(runtime.body).toEqual({ ...before, standingRootY: .037 });
    expect(girl.body).toEqual(before);
    expect(() => assemble({
      model: "avatar/model.prefab.bundle", native: { ...native, standingRootY: -1 },
    })).toThrow();
  });

  it("grants interactive and shared actions, but never controls or unused clips", () => {
    const runtime = assemble({});
    expect(runtime.idle.base).toBe(girl.actions.find(a => a.key === "idle")!.id);
    expect(runtime.bodyType).toBe("girl");
    expect(runtime.body).toEqual(girl.body);
    expect(runtime.actions.some(a => a.key === "climb-up")).toBe(false);
    expect(runtime.programActionIds).toContain(girl.actions.find(a => a.key === "jump")!.id);
    const interactions = runtime.actions.filter(a => !runtime.programActionIds?.includes(a.id));
    expect(interactions).toHaveLength(21);
    expect(interactions.find(a => a.key === "nod")?.playback.layer).toBe("head");
    expect(interactions.find(a => a.key === "greet")?.playback.layer).toBe("upperBody");
    const think = girl.actions.find(a => a.key === "think")!;
    expect(interactions.find(a => a.key === "think")?.playback).toMatchObject({
      motionSha256: think.sha256, enterSha256: think.enterSha256, exitSha256: think.exitSha256,
      kind: "loop", layer: "body", enter: join(root, "girl/think-enter.bundle"),
      motion: join(root, "girl/think.bundle"), exit: join(root, "girl/think-exit.bundle"),
    });
    expect(runtime.grants.actions).toEqual(interactions.map(a => a.key));
    const walk = runtime.actions.find(a => a.key === "walk")!;
    const shared = withSharedActions(runtime, [{
      ...walk, id: randomUUID(), playback: { kind: "loop", motion: "shared.bundle" },
      resolvePath: path => "managed/" + path, bundleHashes: new Map([["shared.bundle", "a".repeat(64)]]),
    }]);
    expect(shared.actions.at(-1)!.playback).toMatchObject({ motion: "managed/shared.bundle", motionSha256: "a".repeat(64) });
    expect(shared.actions.filter(a => a.key === "walk")).toEqual([walk]);
    expect(shared.grants.actions).toEqual([...runtime.grants.actions, shared.actions.at(-1)!.key]);
    expect(shared.programActionIds).toEqual(runtime.programActionIds);
    expect(() => assemble({ bodyType: "loli" })).toThrow(/缺少/);
    expect(() => assemble({ bodyType: "unknown" })).toThrow();
    expect(() => assemble({ idle: { base: "unavailable" } })).toThrow();
    expect(() => assemble({ body: { ...girl.body, walk: { action: "bogus", metersPerSecond: 1 } } })).toThrow();
  });

  it("honors a calibrated replacement without allowing automatic clips into the whitelist", () => {
    const action = { key: "walk", name: "专属行走", description: "个人步态",
      playback: { kind: "loop", motion: "walk.bundle" } };
    const entrance = { ...action, key: "arrival", playback: { kind: "oneShot", motion: "entry.bundle" } };
    const fields = { actions: [action, entrance], entrance: "arrival", body: { ...girl.body, height: 1.64 } };
    const runtime = assemble(fields);
    expect(runtime.body?.height).toBe(1.64);
    expect(runtime.actions).toHaveLength(girl.actions.filter(a => bodyActionUsage(a) !== "unused").length + 1);
    expect(runtime.actions[0]!.playback.motion).toBe("own/walk.bundle");
    expect(runtime.programActionIds).toContain(runtime.actions[0]!.id);
    expect(runtime.entrance).toBe(runtime.actions[1]!.id);
    expect(runtime.programActionIds).not.toContain(runtime.entrance);
    for (const key of ["walk", "arrival"])
      expect(() => assemble({ ...fields, aiWhitelist: { actions: [key] } })).toThrow();
    expect(() => assemble({ ...fields, idle: { variations: ["arrival"] } })).toThrow();
    expect(() => assemble({ ...fields, entrance: "walk" })).toThrow();
    expect(() => assemble({ actions: [{ ...entrance, key: "run" }] })).toThrow();
    expect(() => assemble({ actions: [{ ...action, playback: { ...action.playback, layer: "upperBody" } }] })).toThrow();
  });

  it("provides 19 interactive actions for loli and lady and filters by native.interactiveActions", async () => {
    const full = await loadBodyLibrary(root);
    for (const bodyType of ["loli", "lady"] as const) {
      const runtime = assemble({ bodyType }, full);
      const interactions = runtime.actions.filter(a => !runtime.programActionIds?.includes(a.id));
      expect(interactions).toHaveLength(19);
      expect(interactions.some(a => a.key === "akimbo")).toBe(true);
      expect(interactions.some(a => a.key === "read")).toBe(false);
    }
    const native = {
      packageId: randomUUID(), platform: "StandaloneWindows64", modelSha256: "2".repeat(64),
      interactiveActions: ["greet", "akimbo"],
    };
    const filtered = assemble({ bodyType: "loli", model: "avatar/model.prefab.bundle", native }, full);
    const interactions = filtered.actions.filter(a => !filtered.programActionIds?.includes(a.id));
    expect(interactions.map(a => a.key)).toEqual(["greet", "akimbo"]);
    expect(filtered.grants.actions).toEqual(["greet", "akimbo"]);
    const timing = { startBlend: .25, loopAt: .8, loopBlend: .2, loopOffset: .05,
      exitBlend: .4, exitOffset: 0, returnAt: .9, returnBlend: .25 };
    const withTiming = (value: unknown) => assemble({ bodyType: "loli", model: "avatar/model.prefab.bundle",
      native: { ...native, interactionTimings: { akimbo: value } } }, full);
    const timed = withTiming(timing);
    expect(timed.actions.find(a => a.key === "akimbo")?.playback.interaction).toEqual(timing);
    expect(timed.actions.find(a => a.key === "greet")?.playback.interaction).toBeUndefined();
    expect(() => withTiming({ ...timing, loopAt: 1.1 })).toThrow();
    expect(() => withTiming({ ...timing, exitOffset: .95 })).toThrow();
  });

  it("publishes a complete update, rejects broken files and preserves a running snapshot", async () => {
    const temp = await mkdtemp(join(tmpdir(), "katarune-bodies-"));
    try {
      const source = join(temp, "source"), target = join(temp, "library");
      await mkdir(join(source, "girl"), { recursive: true });
      const profile = {
        ...girl, body: { height: 1.6, radius: .2, standingRootY: 0, walk: girl.body.walk },
        actions: girl.actions.filter(a => ["idle", "walk"].includes(a.key)),
      };
      const profiles = bodyTypeSchema.options.map(bodyType => ({ ...structuredClone(profile), bodyType }));
      for (const { playback } of profile.actions) await copyFile(join(root, playback.motion), join(source, playback.motion));
      async function install() {
        await writeFile(join(source, "manifest.json"), JSON.stringify({ ...catalog, profiles }));
        await promisify(execFile)(process.execPath, ["scripts/body-types.mjs", source, target], { windowsHide: true });
      }
      await install();
      const before = await loadBodyLibrary(target);
      const old = assemble({}, before).actions[0]!.playback.motion;
      expect(old).toBe(join(target, "girl/idle.bundle"));
      profiles[0]!.actions[0]!.sha256 = "0".repeat(64);
      await expect(install()).rejects.toThrow();
      expect(await loadBodyLibrary(target)).toEqual(before);
      const next = girl.actions.find(a => a.key === "run")!;
      await copyFile(join(root, next.playback.motion), join(source, next.playback.motion));
      profiles[0]!.actions[0]!.playback.motion = next.playback.motion;
      profiles[0]!.actions[0]!.sha256 = next.sha256;
      await install();
      const current = await loadBodyLibrary(target);
      expect(assemble({}, current).actions[0]!.playback.motion).not.toBe(old);
      expect(assemble({}, before).actions[0]!.playback.motion).toBe(old);
      expect(await readFile(old)).toEqual(await readFile(join(root, profile.actions[0]!.playback.motion)));
      profiles[2]!.body.walk!.action = "not-found";
      await expect(install()).rejects.toThrow();
      expect(await loadBodyLibrary(target)).toEqual(current);
    } finally { await rm(temp, { recursive: true, force: true }); }
  }, 30_000);
});

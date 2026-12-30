import { cameraGlb, packGlb } from "./cameraGlbFixture.mjs";
import assert from "node:assert/strict";
import { createHash, randomUUID } from "node:crypto";
import { mkdtemp, readFile, writeFile, rm, readdir, rename } from "node:fs/promises";
import { existsSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { app } from "electron";
import BetterSqlite3 from "better-sqlite3";
import { openDatabase } from "../src/main/database/database";
import { createAssetService } from "../src/main/assets/assetService";
import { CharacterPackageService } from "../src/main/characters/characterPackageService";
import { readLegacyVrmInfo, readVrmMetadata } from "../src/main/characters/vrmMetadata";
import { validateCharacterPackage } from "../src/main/avatar/validateCharacterPackage";
import {
  validateModelMetadata,
  validateModelSettings,
  validateProviderSettings,
} from "../src/main/ai/providerDefinitions";
import { characterPackageManifestSchema, DEFAULT_PACKAGE_ID, type PackageProgress, type RuntimeCharacterPackage } from "../src/shared/characterPackages";
import { packageZip } from "./packageZip";
import { bodyActionUsage, loadBodyLibrary } from "../src/main/characters/bodyLibrary";
import { parseActionPackManifest } from "../src/main/characters/packageArchive";
import { writePackageZip } from "../src/main/characters/zipWriter";
import { packageAnimationFiles, packageAudioFiles, packageCameraFiles, packageSubtitleFiles } from "../src/shared/characterPackages";

function modelFixture(name: string): Buffer {
  return packGlb({ asset: { version: "2.0" }, extensions: { VRMC_vrm: { specVersion: "1.0", meta: { name } } } });
}
function vrmaFixture(name: string): Buffer {
  return packGlb({
    asset: { version: "2.0" },
    animations: [{ name }],
    extensions: { VRMC_vrm_animation: { specVersion: "1.0" } },
  });
}

void app
  .whenReady()
  .then(async () => {
    const directory = await mkdtemp(
      join(tmpdir(), "katarune-package-integration-"),
    );
    const options = {
      userDataPath: directory,
      appPath: process.cwd(),
      configValidator: {
        validateModelMetadata,
        validateModelSettings,
        validateProviderSettings,
      },
    };
    let db = openDatabase(options);
    const images = join(process.cwd(), "resources/characters");
    const assets = createAssetService({
      userDataPath: directory,
      characterResourcesPath: images,
    });
    let failValidation = false,
      cancelValidation = false;
    let validateAudio: ((pack: RuntimeCharacterPackage) => Promise<void>) | undefined;
    let deletionDuringValidation: string | undefined;
    const realLegacyModel = process.env.KATARUNE_TEST_LEGACY_VRM;
    let conversions = 0;
    const service = new CharacterPackageService(
      db,
      assets,
      directory,
      join(images, "default-package"),
      async (_pack, signal) => {
        if (deletionDuringValidation)
          assert.throws(
            () => service.remove(deletionDuringValidation!),
            /正在导入/,
          );
        if (failValidation) throw new Error("bad VRM fixture");
        if (cancelValidation) {
          service.cancel(currentRequest);
          signal.throwIfAborted();
        }
        for (const id of _pack.idle.variations) {
          const fallback = service.runtime(DEFAULT_PACKAGE_ID).actions.find(action => action.id === id);
          if (fallback) assert.deepEqual(_pack.actions.find(action => action.id === id)?.playback, fallback.playback);
        }
        await validateAudio?.(_pack);
      },
    );
    let currentRequest = randomUUID();
    try {
      const oldPortrait = db.listCharacters().characters[0]!.portraitAssetId;
      await service.initialize();
      const builtin = service.detail(DEFAULT_PACKAGE_ID);
      assert.deepEqual(
        builtin.actions.map(action => action.key).sort(),
        builtin.manifest.actions.map(action => action.key).sort(),
      );
      assert.equal(builtin.manifest.formatVersion, 4);
      const builtinRuntime = service.runtime(DEFAULT_PACKAGE_ID);
      const library = await loadBodyLibrary(join(images, "body-types"));
      const girl = library.profiles.get("girl")!;
      const activeClips = girl.actions.filter(a => bodyActionUsage(a) !== "unused");
      const interactive = activeClips.filter(a => a.interactive).map(a => a.key);
      assert.deepEqual(builtin.actions.map(a => a.key).sort(), ["idle-variation-01", "idle-variation-02"]);
      assert.equal(builtin.manifest.bodyType, "girl");
      assert.ok(builtinRuntime.body?.gaits?.length);
      assert.equal(builtinRuntime.model, join(images, "default-package/avatar/model.vrm"));
      assert.equal(builtinRuntime.actions.length, activeClips.length + 2);
      assert.deepEqual(builtinRuntime.grants.actions, ["idle-variation-01", "idle-variation-02", ...interactive]);
      assert.equal(builtinRuntime.grants.expressions.length, 5);
      assert.equal(builtinRuntime.actions.find(a => a.id === builtinRuntime.idle.base)?.playback.motion,
        join(library.root, activeClips.find(a => a.key === "idle")!.playback.motion));
      assert.deepEqual(builtinRuntime.idle.variations.map(id => builtinRuntime.actions.find(a => a.id === id)?.key),
        ["idle-variation-01", "idle-variation-02"]);
      assert.deepEqual(builtinRuntime.bindings, []);
      const partner = db.listCharacters().characters[0]!;
      const catalog = service.actionLibrary(partner.id, DEFAULT_PACKAGE_ID);
      assert.equal(catalog.filter(a => a.source === "body" && a.enabled).length, 21);
      assert.equal(catalog.filter(a => a.source === "package" && a.enabled).length, 2);
      assert.ok(catalog.every(a => !("playback" in a)));
      for (const key of ["clap", "idle-variation-01"]) {
        const action = catalog.find(a => a.key === key)!;
        const target = service.builtinTarget(builtinRuntime, action.id)!;
        const candidate = service.changeAction(builtinRuntime, { actionId: action.id, enabled: false });
        db.setBuiltinAction(partner.id, DEFAULT_PACKAGE_ID, target, false);
        assert.deepEqual(service.runtimeForCharacter(partner.id), candidate);
        assert.ok(!candidate.grants.actions.includes(key));
        assert.equal(service.actionLibrary(partner.id, DEFAULT_PACKAGE_ID).find(a => a.key === key)?.enabled, false);
        db.setBuiltinAction(partner.id, DEFAULT_PACKAGE_ID, target, true);
        assert.deepEqual(service.runtimeForCharacter(partner.id), builtinRuntime);
      }
      {
        const dir = join(images, "../shared-actions");
        const data = await readFile(join(dir, "manifest.json"), "utf8");
        const manifest = parseActionPackManifest(data);
        const paths = [...packageAnimationFiles(manifest), ...packageAudioFiles(manifest),
          ...packageSubtitleFiles(manifest), ...packageCameraFiles(manifest)];
        const zip = join(directory, "default-actions.zip");
        await writePackageZip([{ name: "manifest.json", data },
          ...paths.map(name => ({ name, filePath: join(dir, name) }))], zip, directory);
        const imported = await service.importActionPack(zip, randomUUID(), () => {});
        assert.equal(imported.length, 2);
        assert.ok(imported.every(a => !builtinRuntime.actions.some(b => b.key === a.key)));
        assert.deepEqual(service.runtime(DEFAULT_PACKAGE_ID, partner.id), builtinRuntime);
        for (const action of imported) db.setSharedAction(partner.id, DEFAULT_PACKAGE_ID, action.id, true);
        const enabled = service.runtimeForCharacter(partner.id);
        assert.equal(enabled.grants.actions.length, builtinRuntime.grants.actions.length + 2);
        assert.deepEqual(enabled.body, builtinRuntime.body);
        for (const action of imported) {
          const loaded = enabled.actions.find(a => a.id === action.id)!;
          assert.ok(enabled.grants.actions.includes(loaded.key));
          const playback = loaded.playback;
          assert.ok(playback.kind === "performance" && playback.camera?.kind === "track");
          assert.equal(playback.camera.referenceHeight, action.key === "sad-water" ? 1.7653304392347835 : 1.6553590819239616);
          assert.ok([playback.audio, playback.subtitles, playback.motion, playback.camera.file].every(path => path && existsSync(path)));
          db.setSharedAction(partner.id, DEFAULT_PACKAGE_ID, action.id, false);
          service.deleteSharedAction(action.id);
        }
        assert.deepEqual(service.runtimeForCharacter(partner.id), builtinRuntime);
      }
      // Existing installations must drop retired builtin actions without assigning
      // new identities to the retained variants on their next initialization.
      const installedBuiltin = db.fetchCharacterPackage(DEFAULT_PACKAGE_ID);
      const retired = { ...builtin.actions[0]!, id: randomUUID(), key: "retired-full", name: "旧全身版本" };
      db.registerCharacterPackage({
        id: installedBuiltin.id, builtin: true, sourceHash: null, manifest: installedBuiltin.manifest,
        portraitAssetId: installedBuiltin.portraitAssetId, thumbnailAssetId: installedBuiltin.thumbnailAssetId,
        resources: installedBuiltin.resources, newAssets: [], actions: [...builtin.actions, retired],
      });
      await service.initialize();
      assert.deepEqual(service.detail(DEFAULT_PACKAGE_ID).actions.map(action => action.id), builtin.actions.map(action => action.id));
      assert.ok(!service.detail(DEFAULT_PACKAGE_ID).actions.some(action => action.id === retired.id));
      assert.throws(() => service.remove(DEFAULT_PACKAGE_ID), /不可删除/);
      assert.ok(
        db
          .listCharacters()
          .characters.every(
            (c) =>
              c.packageId === DEFAULT_PACKAGE_ID &&
              c.packagePortraitAssetId === builtin.portraitAssetId,
          ),
      );
      assert.equal(
        db.listCharacters().characters[0]!.portraitAssetId,
        oldPortrait,
      );
      const portrait = await readFile(join(images, "default-package/avatar/portrait.png"));
      // Offline releases retain one package identity across replacements.
      const originalRoot = process.env.KATARUNE_ORIGINAL_OUTPUT;
      const player = process.env.KATARUNE_AVATAR_PLAYER;
      if (originalRoot && player) {
        const production = new CharacterPackageService(db, assets, directory, join(images, "default-package"),
          (pack, signal) => validateCharacterPackage(player, pack, signal));
        await production.initialize();
        const archive = join(originalRoot, "marionette.zip");
        const installed = await production.import(archive, randomUUID(), () => {});
        assert.ok(installed.manifest.native);
        const runtime = production.runtime(installed.id);
        assert.ok(runtime.prefab);
        assert.ok(installed.manifest.native.motion && runtime.originalMotionJson);
        assert.deepEqual(JSON.parse(runtime.originalMotionJson), installed.manifest.native.motion);
        const { motion, ...native } = installed.manifest.native;
        const accepts = (value: unknown) => characterPackageManifestSchema.safeParse({
          ...installed.manifest, native: { ...native, motion: value },
        }).success;
        assert.ok(accepts(motion));
        // A generic native prefab need not carry motion data. The Player checks
        // whether the loaded model actually has an OriginalAvatarBinding.
        assert.ok(accepts(undefined));
        assert.ok(!accepts({ ...motion, air: undefined }));
        assert.ok(!accepts({ ...motion, events: undefined }));
        assert.ok(!accepts({ ...motion, events: motion.events.map(event => ({
          ...event, transition: event.frames + 1,
        })) }));
        assert.ok(!accepts({ ...motion, defaultBlendFrames: 4 }));
        assert.ok(!accepts({ ...motion, air: { ...motion.air, landingPhase: { run: 1, sprint: 0 } } }));
        await validateCharacterPackage(player, runtime, new AbortController().signal);
        assert.equal((await production.import(archive, randomUUID(), () => {})).id, installed.id);
        production.remove(installed.id);
        console.log("Offline original archive passed Player validation before and after installation.");
      }
      const prefabZip = join(directory, "native-typed.zip");
      const packageId = randomUUID();
      async function release(version: string, corrupt = false) {
        const bytes = Buffer.from("UnityFS\0model-" + version);
        await writeFile(prefabZip, packageZip([
          { name: "manifest.json", data: JSON.stringify({
            formatVersion: 4, version, name: "体型样本", bodyType: "girl",
            options: [
              { type: "boolean", key: "duckHeart", name: "机械鸭爱心", default: false },
              { type: "enum", key: "form", name: "衣装", default: "dark", choices: [
                { value: "dark", name: "深色" }, { value: version === "1.0.0" ? "light" : "blue", name: "其他" },
              ] },
            ],
            portrait: "portrait.png", model: "model.prefab.bundle", actions: [],
            native: { packageId, platform: "StandaloneWindows64",
              modelSha256: corrupt ? "0".repeat(64) : createHash("sha256").update(bytes).digest("hex") },
          }) },
          { name: "portrait.png", data: portrait },
          { name: "model.prefab.bundle", data: bytes },
        ]));
        return service.import(prefabZip, randomUUID(), () => {});
      }
      const typed = await release("1.0.0");
      await assert.rejects(release("1.0.1", true), /摘要不一致/);
      assert.equal(service.detail(typed.id).manifest.version, "1.0.0");
      assert.equal(typed.actions.length, 0);
      const otherOwner = db.createCharacter({ name: "同包伙伴", modelConfigId: null, speechModelConfigId: null,
        speechVoice: null, systemPrompt: "测试伙伴" });
      const owners = [partner, otherOwner];
      for (const c of owners) db.bindCharacterPackage(c.id, typed.id);
      const resolved = service.runtime(typed.id);
      assert.equal(resolved.prefab, true);
      const scope = { characterId: owners[0]!.id, packageId: typed.id };
      const heart = { ...scope, key: "duckHeart", value: true };
      const changed = service.changeOption(resolved, heart);
      assert.equal(changed.options?.[0]?.value, "true");
      assert.throws(() => service.changeOption(resolved, { ...heart, value: "true" }));
      assert.throws(() => service.changeOption(resolved, { ...heart, key: "missing" }));
      assert.throws(() => service.packageOptions(scope.characterId, DEFAULT_PACKAGE_ID));
      assert.throws(() => db.setPackageOption({ ...heart, packageId: DEFAULT_PACKAGE_ID }));
      db.setPackageOption(heart);
      db.setPackageOption({ ...scope, key: "form", value: "light" });
      assert.deepEqual(service.runtimeForCharacter(scope.characterId).options, [
        { key: "duckHeart", value: "true" }, { key: "form", value: "light" },
      ]);
      assert.deepEqual(service.runtimeForCharacter(owners[1]!.id).options, resolved.options);
      db.bindCharacterPackage(scope.characterId, DEFAULT_PACKAGE_ID);
      db.bindCharacterPackage(scope.characterId, typed.id);
      assert.equal(service.packageOptions(scope.characterId, typed.id)[0]!.value, true);
      assert.deepEqual(resolved.body, girl.body);
      assert.deepEqual(resolved.programActionIds, activeClips.filter(a => !a.interactive).map(a => a.id));
      assert.equal((await release("2.0.0")).id, typed.id);
      assert.deepEqual(service.packageOptions(scope.characterId, typed.id).map(o => o.value), [true, "dark"]);
      assert.equal(db.packageOptionValues(scope.characterId, typed.id).size, 1);
      db.setPackageOption({ ...heart, value: null });
      assert.deepEqual(service.runtimeForCharacter(scope.characterId).options, resolved.options);
      db.setPackageOption(heart);
      assert.equal(service.list().filter(p => p.manifest.native?.packageId === packageId).length, 1);
      for (const c of owners) {
        const updated = service.runtimeForCharacter(c.id);
        assert.equal(updated.id, typed.id);
        assert.deepEqual(await readFile(updated.model), Buffer.from("UnityFS\0model-2.0.0"));
        db.bindCharacterPackage(c.id, DEFAULT_PACKAGE_ID);
      }
      assert.ok(!existsSync(resolved.model));
      service.remove(typed.id);
      assert.equal(db.packageOptionValues(scope.characterId, typed.id).size, 0);
      db.deleteCharacter(otherOwner.id);

      const makeZip = async (
        name: string,
        extra: Parameters<typeof packageZip>[0] = [],
        manifestBytes?: Buffer,
      ) => {
        const path = join(directory, `${name}.zip`);
        const manifest = {
          formatVersion: 4,
          name,
          version: "1.0.0",
          portrait: "portrait.png",
          model: "avatar.vrm",
          bindings: {},
          actions: [
            { key: "wave", name: "挥手", description: "问候", playback: { kind: "oneShot", motion: "wave.vrma" } },
          ],
        };
        await writeFile(
          path,
          packageZip([
            {
              name: "manifest.json",
              data: manifestBytes ?? JSON.stringify(manifest),
            },
            { name: "portrait.png", data: portrait },
            { name: "avatar.vrm", data: modelFixture("角色包测试模型") },
            {
              name: "wave.vrma",
              data: "animation fixture validated by callback",
            },
            ...extra,
          ]),
        );
        return path;
      };
      await assert.rejects(
        service.import(
          await makeZip(
            "invalid-utf8",
            [],
            Buffer.concat([
              Buffer.from('{"formatVersion":1,"name":"'),
              Buffer.from([0x80]),
              Buffer.from(
                '","version":"1","portrait":"portrait.png","model":"avatar.vrm","systemActions":{},"actions":[{"name":"挥手","description":"问候","file":"wave.vrma"}]}',
              ),
            ]),
          ),
          randomUUID(),
          () => {},
        ),
        /encoded|encoding|UTF-8/i,
      );
      const firstZip = await makeZip("first"),
        secondZip = await makeZip("second");
      const first = await service.import(firstZip, randomUUID(), () => {});
      const firstRuntime = service.runtime(first.id);
      assert.deepEqual(firstRuntime.idle.variations, [], "整包不能混入其他人物的待机动作");
      const repeated = await service.import(firstZip, randomUUID(), () => {});
      assert.equal(repeated.id, first.id);
      assert.equal(repeated.actions[0]!.id, first.actions[0]!.id);
      deletionDuringValidation = first.id;
      const second = await service.import(secondZip, randomUUID(), () => {});
      deletionDuringValidation = undefined;
      assert.notEqual(second.id, first.id);
      assert.notEqual(second.actions[0]!.id, first.actions[0]!.id);
      assert.equal(
        firstRuntime.model,
        service.runtime(second.id).model,
      );
      assert.equal(
        firstRuntime.actions[0]!.playback.motion,
        service.runtime(second.id).actions[0]!.playback.motion,
      );
      const role = db.createCharacter({
        name: "独立角色",
        modelConfigId: null,
        speechModelConfigId: null,
        speechVoice: null,
        systemPrompt: "保留提示词",
      });
      assert.equal(role.packageId, DEFAULT_PACKAGE_ID);
      assert.deepEqual(service.runtimeForCharacter(role.id), builtinRuntime);
      assert.equal(role.packageThumbnailAssetId, installedBuiltin.thumbnailAssetId);
      for (const thumbnail of [undefined, "thumbnail.png"]) {
        const name = thumbnail ? "thumbnail-only" : "no-images";
        const file = join(directory, name + ".zip");
        const manifest = { formatVersion: 4, name, version: "1.0.0", model: "avatar.vrm", thumbnail, actions: [] };
        await writeFile(file, packageZip([
          { name: "manifest.json", data: JSON.stringify(manifest) },
          { name: manifest.model, data: modelFixture(name) },
          ...(thumbnail ? [{ name: thumbnail, data: await readFile(join(images, "default-package/avatar/thumbnail.png")) }] : []),
        ]));
        const pack = await service.import(file, randomUUID(), () => {});
        assert.ok(service.list().some(item => item.id === pack.id));
        db.bindCharacterPackage(role.id, pack.id);
        assert.equal(db.fetchCharacter(role.id).packagePortraitAssetId, null);
        assert.equal(db.fetchCharacter(role.id).packageThumbnailAssetId, thumbnail ? installedBuiltin.thumbnailAssetId : null);
        const exported = join(directory, name + "-export.zip");
        await service.exportCharacterToPackage(role.id, exported);
        const copy = await service.import(exported, randomUUID(), () => {});
        assert.equal(copy.manifest.portrait, undefined);
        assert.equal(copy.thumbnailAssetId, pack.thumbnailAssetId);
        db.bindCharacterPackage(role.id, DEFAULT_PACKAGE_ID);
        service.remove(copy.id);
        service.remove(pack.id);
      }
      db.bindCharacterPackage(role.id, first.id);
      assert.deepEqual(service.runtimeForCharacter(role.id), firstRuntime);
      assert.throws(() => service.remove(first.id), /先更换/);
      const extraPack = await service.import(
        await makeZip("extra", [{ name: "unreferenced.dll", data: "no" }]),
        randomUUID(),
        () => {},
      );
      assert.ok(!db.fetchCharacterPackage(extraPack.id).resources.some(r => r.path === "unreferenced.dll"));
      service.remove(extraPack.id);
      assert.deepEqual(await readdir(join(directory, "package-staging")), []);
      const actionId = first.actions[0]!.id;
      const v2Manifest = {
        formatVersion: 4, name: "循环测试包", version: "1.0.0", portrait: "portrait.png", model: "avatar.vrm",
        bindings: { think: "think" },
        actions: [
          { key: "001", name: "问候", description: "打招呼", playback: { kind: "oneShot", motion: "wave.vrma" } },
          { key: "hold-arms", name: "抱臂", description: "保持姿态", playback: { kind: "loop", motion: "loop.vrma" } },
          { key: "think", name: "思考", description: "思考姿态", playback: { kind: "loop", enter: "wave.vrma", motion: "loop.vrma", exit: "exit.vrma" } },
        ],
      };
      const v2 = await service.import(await makeZip("v2", [
        { name: "loop.vrma", data: "loop fixture validated by callback" },
        { name: "exit.vrma", data: "exit fixture validated by callback" },
      ], Buffer.from(JSON.stringify(v2Manifest))), randomUUID(), () => {});
      const v2Runtime = service.runtime(v2.id);
      assert.equal(v2Runtime.actions[0]!.key, "001");
      assert.equal(v2Runtime.actions[1]!.key, "hold-arms");
      assert.equal(v2Runtime.bindings[0]?.actionId, v2Runtime.actions.find(a => a.key === "think")?.id);
      assert.equal(v2Runtime.actions.find(a => a.key === "think")?.playback.kind, "loop");
      assert.equal(v2Runtime.descriptorVersion, 1);
      assert.equal(v2Runtime.actions.find(a => a.key === "think")?.playback.blendSeconds, .2);
      const v2Id = v2.actions[0]!.id;
      const nativeBytes = Buffer.from("UnityFS\0native clip validated by the Unity callback");
      const nativeManifest = {
        ...v2Manifest, name: "原生与 VRMA 混合包", bindings: {}, idle: { base: "idle", variations: [] },
        actions: [
          { key: "idle", name: "站立", description: "原生人体片段", playback: { kind: "loop", motion: "standby.bundle" } },
          { key: "mixed", name: "混合阶段", description: "复用同一原生资源", playback: { kind: "loop", enter: "wave.vrma", motion: "standby.bundle", exit: "wave.vrma" } },
        ],
      };
      const nativeZip = await makeZip("native", [{ name: "standby.bundle", data: nativeBytes }], Buffer.from(JSON.stringify(nativeManifest)));
      const nativePack = await service.import(nativeZip, randomUUID(), () => {});
      const nativeRepeated = await service.import(nativeZip, randomUUID(), () => {});
      assert.deepEqual(nativeRepeated.actions.map(a => a.id), nativePack.actions.map(a => a.id));
      const nativeResource = db.fetchCharacterPackage(nativePack.id).resources.find(r => r.path === "standby.bundle")!;
      assert.equal(db.fetchAsset(nativeResource.assetId).mimeType, "application/vnd.unity.assetbundle");
      const mixed = service.runtime(nativePack.id).actions.find(a => a.key === "mixed")!.playback;
      assert.equal(mixed.motionSha256, createHash("sha256").update(nativeBytes).digest("hex"));
      assert.equal(mixed.enterSha256, undefined, "VRMA phases must use the VRMA loader");
      assert.deepEqual(await readFile(service.runtime(nativePack.id).actions[0]!.playback.motion), nativeBytes, "Native bytes survive publication under an opaque asset path");
      const rejectedManifest = { ...nativeManifest, actions: nativeManifest.actions.map(a => ({ ...a, playback: { ...a.playback, motion: "standby.anim" } })) };
      await assert.rejects(service.import(await makeZip("raw-anim", [{ name: "standby.anim", data: nativeBytes }], Buffer.from(JSON.stringify(rejectedManifest))), randomUUID(), () => {}), /扩展名/);
      service.remove(nativePack.id);
      const music = Buffer.from("opaque MP3 fixture");
      const danceManifest = {
        ...v2Manifest, name: "舞蹈测试包", bindings: {},
        actions: [{ key: "dance", name: "短舞", description: "合成测试素材", playback: {
          kind: "performance", motion: "wave.vrma", audio: "music.mp3", subtitles: "lyrics.srt", camera: { kind: "presets", keys: [{ at: 0, view: "center" }, { at: .5, view: "closeup" }] },
        } }],
      };
      const lyrics = "1\n00:00:00,100 --> 00:00:00,900\n合成字幕";
      const danceMedia = [{ name: "music.mp3", data: music }, { name: "lyrics.srt", data: lyrics }];
      const danceZip = await makeZip("dance", danceMedia, Buffer.from(JSON.stringify(danceManifest)));
      const dance = await service.import(danceZip, randomUUID(), () => {});
      const repeatedDance = await service.import(danceZip, randomUUID(), () => {});
      assert.equal(repeatedDance.actions[0]!.id, dance.actions[0]!.id);
      const dancePlayback = service.runtime(dance.id).actions[0]!.playback;
      assert.equal(dancePlayback.kind, "performance");
      assert.ok(dancePlayback.kind === "performance");
      const musicResource = db.fetchCharacterPackage(dance.id).resources.find(resource => resource.path === "music.mp3");
      assert.ok(musicResource);
      assert.equal(dancePlayback.audio, assets.resolveManagedPath(musicResource.assetId));
      assert.deepEqual(dancePlayback.camera, danceManifest.actions[0]!.playback.camera);
      assert.equal(db.fetchAsset(musicResource.assetId).kind, "character_audio");
      assert.equal(db.fetchAsset(musicResource.assetId).mimeType, "audio/mpeg");
      const subtitleResource = db.fetchCharacterPackage(dance.id).resources.find(resource => resource.path === "lyrics.srt");
      assert.ok(subtitleResource);
      assert.equal(dancePlayback.subtitles, assets.resolveManagedPath(subtitleResource.assetId));
      assert.equal(db.fetchAsset(subtitleResource.assetId).kind, "character_subtitle");
      assert.equal(db.fetchAsset(subtitleResource.assetId).mimeType, "application/x-subrip");
      const musicPath = assets.resolveManagedPath(musicResource.assetId);
      const subtitlePath = assets.resolveManagedPath(subtitleResource.assetId);
      for (const name of ["music.custom", "music"]) {
        const expectedAudio = Buffer.from(`opaque native audio fixture: ${name}`);
        const nativeManifest = { ...danceManifest, name, actions: danceManifest.actions.map(action => ({
          ...action, playback: { ...action.playback, audio: name },
        })) };
        const native = await service.import(await makeZip(`dance-${name}`, [{ name, data: expectedAudio }, { name: "lyrics.srt", data: lyrics }], Buffer.from(JSON.stringify(nativeManifest))), randomUUID(), () => {});
        const nativeResource = db.fetchCharacterPackage(native.id).resources.find(resource => resource.path === name);
        assert.ok(nativeResource);
        assert.equal(db.fetchAsset(nativeResource.assetId).mimeType, "application/octet-stream");
        service.remove(native.id);
        assert.equal(existsSync(assets.resolveManagedPath(nativeResource.assetId)), false);
        assert.equal(existsSync(subtitlePath), true, "removing a package must retain subtitles still used by another package");
      }
      const danceCount = service.list().length;
      const existingAssetIds = db.listAssets().map(asset => asset.id).sort();
      await assert.rejects(service.import(await makeZip("dance-missing-audio", [], Buffer.from(JSON.stringify(danceManifest))), randomUUID(), () => {}), /资源不存在/);
      await assert.rejects(service.import(await makeZip("dance-empty-audio", [{ name: "music.mp3", data: "" }, { name: "lyrics.srt", data: lyrics }], Buffer.from(JSON.stringify(danceManifest))), randomUUID(), () => {}), /资源大小/);
      await assert.rejects(service.import(await makeZip("dance-missing-subtitles", [{ name: "music.mp3", data: music }], Buffer.from(JSON.stringify(danceManifest))), randomUUID(), () => {}), /资源不存在/);
      assert.equal(service.list().length, danceCount, "failed music validation must not publish a partial package");
      assert.deepEqual(db.listAssets().map(asset => asset.id).sort(), existingAssetIds, "failed import must preserve existing asset records");
      assert.deepEqual(await readFile(musicPath), music, "failed import must preserve existing music bytes");
      assert.deepEqual(await readdir(join(directory, "package-staging")), [], "failed import must clear staged resources");
      const cameraData = cameraGlb();
      const cameraManifest = { ...v2Manifest, name: "镜头测试包", bindings: {}, actions: [{ key: "track", name: "镜头舞蹈", description: "合成镜头", playback: { kind: "performance", motion: "wave.vrma", camera: { kind: "track", file: "camera.glb", shots: [{ at: 0, node: "MainCamera" }] } } }] };
      const cameraZip = await makeZip("camera", [{ name: "camera.glb", data: cameraData }], Buffer.from(JSON.stringify(cameraManifest)));
      const cameraPackage = await service.import(cameraZip, randomUUID(), () => {});
      const cameraResource = db.fetchCharacterPackage(cameraPackage.id).resources.find(resource => resource.path === "camera.glb");
      assert.ok(cameraResource);
      const cameraPath = assets.resolveManagedPath(cameraResource.assetId);
      assert.equal(db.fetchAsset(cameraResource.assetId).kind, "character_camera");
      assert.equal(db.fetchAsset(cameraResource.assetId).mimeType, "model/gltf-binary");
      const cameraPlayback = service.runtime(cameraPackage.id).actions[0]!.playback;
      assert.ok(cameraPlayback.kind === "performance");
      assert.deepEqual(cameraPlayback.camera, { kind: "track", file: cameraPath, shots: [{ at: 0, node: "MainCamera" }] });
      assert.deepEqual(await readFile(cameraPath), cameraData);
      await assert.rejects(service.import(await makeZip("missing-camera", [], Buffer.from(JSON.stringify(cameraManifest))), randomUUID(), () => {}), /资源不存在/);
      assert.deepEqual(await readFile(cameraPath), cameraData, "failed camera imports preserve the installed resource");
      service.remove(cameraPackage.id);
      assert.equal(existsSync(cameraPath), false);
      service.remove(dance.id);
      assert.equal(existsSync(musicPath), false, "unreferenced package music must be released with the package");
      assert.equal(existsSync(subtitlePath), false, "unreferenced package subtitles must be released with the package");
      // A pre-release record remains untouched, but must not hide valid v2 choices.
      const oldId = randomUUID();
      const oldManifest = JSON.stringify({ ...first.manifest, formatVersion: 1 });
      const raw = new BetterSqlite3(join(directory, "katarune.sqlite"));
      try {
        raw.prepare("INSERT INTO character_packages (id, builtin, source_hash, manifest, portrait_asset_id, thumbnail_asset_id) SELECT ?, 0, NULL, ?, portrait_asset_id, thumbnail_asset_id FROM character_packages WHERE id = ?").run(oldId, oldManifest, first.id);
        assert.ok(!service.list().some(pack => pack.id === oldId));
        assert.ok(service.list().some(pack => pack.id === DEFAULT_PACKAGE_ID));
        assert.throws(() => db.fetchCharacterPackage(oldId), /v4.*重新导入/);
        assert.deepEqual(raw.prepare("SELECT manifest FROM character_packages WHERE id = ?").get(oldId), { manifest: oldManifest });
      } finally { raw.close(); }
      db.close();
      db = openDatabase(options);
      assert.equal(db.fetchCharacter(role.id).packageId, first.id);
      assert.equal(
        db.fetchCharacterPackage(first.id).actions[0]!.id,
        actionId,
      );
      assert.equal(db.fetchCharacter(role.id).systemPrompt, "保留提示词");
      assert.equal(db.fetchCharacterPackage(v2.id).actions[0]!.id, v2Id);
      assert.equal(db.fetchCharacterPackage(v2.id).actions[0]!.key, "001");
      assert.equal(db.fetchCharacterPackage(v2.id).actions[1]!.playback?.kind, "loop");
      db.deleteCharacterPackage(v2.id);
      const sharedModelAssetId = db
        .fetchCharacterPackage(first.id)
        .resources.find((r) => r.path === "avatar.vrm")!.assetId;
      const sharedModel = assets.resolveManagedPath(sharedModelAssetId);
      db.bindCharacterPackage(role.id, DEFAULT_PACKAGE_ID);
      assert.deepEqual(db.deleteCharacterPackage(first.id), []);
      assert.ok(existsSync(sharedModel));
      for (const id of db.deleteCharacterPackage(second.id))
        assets.removeExact(id);
      // The last package reference owns the file. No standalone library entry is created.
      assert.equal(existsSync(sharedModel), false);
      assert.equal(db.fetchCharacter(role.id).name, "独立角色");

      // Imported partners share immutable package resources, never their persona or custom portraits.
      const reopenedService = new CharacterPackageService(
        db,
        assets,
        directory,
        join(images, "default-package"),
        async (pack, signal, convertedVrmPath, onConverted) => {
          if (!convertedVrmPath) return;
          if (failValidation) {
            await writeFile(convertedVrmPath, "interrupted output");
            throw new Error("bad VRM fixture");
          }
          conversions++;
          assert.ok(await readLegacyVrmInfo(pack.model));
          if (realLegacyModel) {
            await validateCharacterPackage(
              process.env.KATARUNE_TEST_AVATAR_PLAYER
                ?? join(process.cwd(), "unity/KataruneAvatar/Builds/Windows-v1/KataruneAvatar.exe"),
              pack, signal, convertedVrmPath, onConverted,
            );
          } else {
            await writeFile(convertedVrmPath, modelFixture("转换后的模型"));
            onConverted?.();
          }
        },
      );
      await reopenedService.initialize();
      assert.ok(reopenedService.listModels().some((m) => m.builtin && m.id === "builtin:default"));
      assert.deepEqual(db.listStoredAvatarActions(), []);
      const importedZip = join(directory, "imported-char.zip");
      await writeFile(
        importedZip,
        packageZip([
          {
            name: "manifest.json",
            data: JSON.stringify({
              formatVersion: 4,
              name: "导入新角色",
              version: "1.5.0",
              author: "创作者甲",
              body: { standingRootY: -0.01, height: 1.52, radius: 0.2 },
              persona: "温柔又可靠的伙伴。",
              aiExpressions: ["smile"],
              expressions: [
                { key: "smile", name: "微笑", description: "表示友好", source: "happy" },
                { key: "shy", name: "害羞", description: "手动", source: "Shy" },
              ],
              portrait: "portrait.png",
              model: "avatar.vrm",
              actions: [
                {
                  key: "wave",
                  name: "新招手",
                  description: "开场挥手",
                  playback: { kind: "oneShot", motion: "wave2.vrma" },
                },
              ],
            }),
          },
          { name: "portrait.png", data: portrait },
          { name: "avatar.vrm", data: modelFixture("独立角色测试模型") },
          { name: "wave2.vrma", data: vrmaFixture("distinct-wave") },
        ]),
      );
      const importedChar = await reopenedService.importCharacterFromPackage(
        importedZip,
        randomUUID(),
        () => {},
      );
      assert.equal(importedChar.name, "导入新角色");
      assert.equal(importedChar.systemPrompt, "温柔又可靠的伙伴。");
      assert.ok(importedChar.packageId !== DEFAULT_PACKAGE_ID);
      const assembledRuntime = reopenedService.runtimeForCharacter(importedChar.id);
      assert.equal(assembledRuntime.bodyType, "girl");
      assert.deepEqual(assembledRuntime.programActionIds, activeClips.filter(a => !a.interactive).map(a => a.id));
      assert.deepEqual(assembledRuntime.actions.map(a => a.key), ["wave", ...activeClips.map(a => a.key)]);
      assert.equal(assembledRuntime.body?.standingRootY, -0.01);
      assert.deepEqual(assembledRuntime.grants, { actions: ["wave", ...interactive], expressions: ["smile"] });
      assert.deepEqual(assembledRuntime.expressions.map(e => e.key), ["smile", "shy"]);
      const sameBody = await reopenedService.importCharacterFromPackage(importedZip, randomUUID(), () => {});
      assert.notEqual(sameBody.id, importedChar.id);
      assert.equal(sameBody.packageId, importedChar.packageId);
      assert.equal(reopenedService.detail(assembledRuntime.id).referenceCount, 2);
      await reopenedService.initialize();
      assert.ok(!db.listStoredAvatarActions().some((action) => action.name === "新招手"));
      assert.ok(!reopenedService.listModels().some((model) => model.name === "导入新角色"));
      assert.deepEqual(reopenedService.runtimeForCharacter(importedChar.id), assembledRuntime);
      db.bindCharacterPackage(role.id, assembledRuntime.id);
      assert.equal(db.fetchCharacter(role.id).systemPrompt, "保留提示词");
      assert.equal(db.fetchCharacter(role.id).name, "独立角色");
      assert.deepEqual(reopenedService.runtimeForCharacter(role.id), assembledRuntime);
      db.bindCharacterPackage(role.id, DEFAULT_PACKAGE_ID);
      assert.deepEqual(reopenedService.runtimeForCharacter(role.id), builtinRuntime);

      // Legacy overrides must not change the selected package's images or its export.
      const legacyImages = new BetterSqlite3(join(directory, "katarune.sqlite"));
      try {
        legacyImages.prepare(
          "UPDATE characters SET custom_portrait_asset_id = ?, custom_thumbnail_asset_id = ? WHERE id = ?",
        ).run(installedBuiltin.thumbnailAssetId, installedBuiltin.portraitAssetId, importedChar.id);
      } finally { legacyImages.close(); }
      const current = db.fetchCharacter(importedChar.id);
      assert.equal(current.packagePortraitAssetId, importedChar.packagePortraitAssetId);
      assert.equal(current.packageThumbnailAssetId, null);
      assert.ok(!("customPortraitAssetId" in current) && !("customThumbnailAssetId" in current));

      assert.throws(() => reopenedService.remove(assembledRuntime.id), /先更换/);

      // Shared actions are local to the selected partner and package. A matching file can be reused
      // without inheriting or changing the package action's identity, usage or AI permission.
      const sharedZip = join(directory, "shared-actions.zip");
      await writeFile(sharedZip, packageZip([
        { name: "manifest.json", data: JSON.stringify({
          formatVersion: 3, kind: "actions", name: "日常动作", version: "1.0.0",
          actions: [
            { key: "wave", name: "共享招手", description: "打招呼", playback: { kind: "oneShot", motion: "hello.vrma" } },
            { key: "jump", name: "共享演出", description: "转身", playback: { kind: "performance", motion: "hello.vrma" } },
          ],
        }) },
        { name: "hello.vrma", data: vrmaFixture("distinct-wave") },
      ]));
      failValidation = true;
      const shared = await reopenedService.importActionPack(sharedZip, randomUUID(), () => {});
      failValidation = false;
      const { id: owner } = importedChar;
      const packId = assembledRuntime.id;
      assert.deepEqual(reopenedService.runtimeForCharacter(owner), assembledRuntime);
      let incremental = assembledRuntime;
      for (const action of [...shared].reverse()) {
        incremental = reopenedService.changeAction(incremental, { actionId: action.id, enabled: true });
        db.setSharedAction(owner, packId, action.id, true);
        assert.deepEqual(incremental, reopenedService.runtimeForCharacter(owner));
      }
      const clap = assembledRuntime.actions.find(a => a.key === "clap")!;
      const perBody = reopenedService.builtinTarget(assembledRuntime, clap.id)!;
      const perPack = reopenedService.builtinTarget(assembledRuntime, assembledRuntime.actions[0]!.id)!;
      db.setBuiltinAction(owner, packId, perBody, false);
      db.setBuiltinAction(owner, packId, perPack, false);
      assert.deepEqual(reopenedService.runtimeForCharacter(sameBody.id), assembledRuntime);
      db.bindCharacterPackage(owner, DEFAULT_PACKAGE_ID);
      const otherPack = reopenedService.runtimeForCharacter(owner);
      assert.ok(!otherPack.grants.actions.includes("clap"));
      assert.ok(otherPack.grants.actions.includes("idle-variation-01"));
      db.bindCharacterPackage(owner, packId);
      assert.ok(!reopenedService.runtimeForCharacter(owner).grants.actions.includes("wave"));
      const restarted = openDatabase(options);
      try {
        const disabled = restarted.disabledActionKeys(owner, packId, "girl");
        assert.deepEqual([...disabled.body], [clap.id]);
        assert.deepEqual([...disabled.pack], ["wave"]);
        assert.equal(restarted.disabledActionKeys(owner, DEFAULT_PACKAGE_ID, "lady").body.size, 0);
        assert.deepEqual(restarted.enabledSharedActionIds(owner).sort(), shared.map(a => a.id).sort());
      } finally {
        restarted.close();
      }
      db.setBuiltinAction(owner, packId, perBody, true);
      db.setBuiltinAction(owner, packId, perPack, true);
      const combined = reopenedService.runtimeForCharacter(owner);
      assert.deepEqual(combined, incremental);
      assert.equal(combined.actions.length, activeClips.length + 3);
      assert.equal(new Set(combined.actions.map(a => a.key)).size, combined.actions.length);
      assert.deepEqual(combined.programActionIds, assembledRuntime.programActionIds);
      const authored = combined.actions.filter(a => !activeClips.some(slot => slot.id === a.id));
      assert.equal(authored.length, 3);
      assert.ok(authored.every(a => a.playback.motion === assembledRuntime.actions[0]!.playback.motion));
      assert.deepEqual(combined.grants.actions, [...assembledRuntime.grants.actions, ...authored.slice(1).map(a => a.key)]);
      assert.ok(!combined.grants.actions.includes("jump"));
      assert.deepEqual(combined.body, assembledRuntime.body);
      assert.deepEqual(combined.grants.expressions, assembledRuntime.grants.expressions);
      assert.deepEqual(reopenedService.runtimeForCharacter(sameBody.id), assembledRuntime);
      db.bindCharacterPackage(owner, DEFAULT_PACKAGE_ID);
      const changedBody = reopenedService.runtimeForCharacter(owner);
      assert.equal(changedBody.model, builtinRuntime.model);
      assert.equal(changedBody.actions.length, builtinRuntime.actions.length + shared.length);
      for (const action of shared) {
        const current = changedBody.actions.find(a => a.id === action.id)!;
        assert.ok(changedBody.grants.actions.includes(current.key));
      }
      assert.equal(reopenedService.actionLibrary(owner, DEFAULT_PACKAGE_ID).filter(a => a.source === "shared" && a.enabled).length, 2);
      db.setSharedAction(owner, DEFAULT_PACKAGE_ID, shared[0]!.id, false);
      assert.throws(() => db.setSharedAction(owner, packId, shared[0]!.id, false));
      db.bindCharacterPackage(owner, packId);
      assert.deepEqual(db.enabledSharedActionIds(owner), [shared[1]!.id]);
      db.setSharedAction(owner, packId, shared[0]!.id, true);
      assert.deepEqual(reopenedService.runtimeForCharacter(owner), combined);
      const enabled = reopenedService.actionLibrary(owner, packId).filter(a => a.source === "shared" && a.enabled);
      assert.equal(enabled.length, 2);
      assert.ok(enabled.every(entry => entry.available && !("resources" in entry)));

      // Export and re-import round-trip.
      const exportedZip = join(directory, "exported-character.zip");
      await reopenedService.exportCharacterToPackage(importedChar.id, exportedZip);
      const roundTripped = await reopenedService.importCharacterFromPackage(
        exportedZip,
        randomUUID(),
        () => {},
      );
      assert.equal(roundTripped.name, "导入新角色");
      assert.equal(roundTripped.systemPrompt, "温柔又可靠的伙伴。");
      assert.equal(roundTripped.packagePortraitAssetId, importedChar.packagePortraitAssetId);
      assert.equal(roundTripped.packageThumbnailAssetId, null);
      const roundTripRuntime = reopenedService.runtimeForCharacter(roundTripped.id);
      assert.deepEqual(roundTripRuntime.actions.map(a => a.name), ["新招手", ...activeClips.map(a => a.name)]);
      assert.deepEqual(roundTripRuntime.programActionIds, assembledRuntime.programActionIds);
      assert.deepEqual(db.fetchCharacterPackage(roundTripRuntime.id).actions.map(a => a.name), ["新招手"]);
      assert.deepEqual(roundTripRuntime.body, assembledRuntime.body);
      assert.deepEqual(roundTripRuntime.grants, assembledRuntime.grants);
      assert.deepEqual(roundTripRuntime.expressions, assembledRuntime.expressions);
      for (const action of shared) {
        db.setSharedAction(sameBody.id, packId, action.id, true);
        reopenedService.deleteSharedAction(action.id);
        for (const characterId of [owner, sameBody.id])
          assert.ok(!db.enabledSharedActionIds(characterId).includes(action.id));
      }
      assert.ok(existsSync(assembledRuntime.actions[0]!.playback.motion));
      assert.deepEqual(reopenedService.runtimeForCharacter(owner), assembledRuntime);
      const original = db.createCharacter({ name: "原有角色", modelConfigId: null, speechModelConfigId: null,
        speechVoice: null, systemPrompt: "保留人格" });
      const beforeSwitch = reopenedService.detail(assembledRuntime.id).referenceCount;
      db.bindCharacterPackage(original.id, assembledRuntime.id);
      db.bindCharacterPackage(original.id, roundTripRuntime.id);
      await reopenedService.initialize();
      assert.equal(reopenedService.detail(assembledRuntime.id).referenceCount, beforeSwitch);
      assert.equal(reopenedService.runtimeForCharacter(original.id).id, roundTripRuntime.id);
      assert.equal(db.fetchCharacter(original.id).systemPrompt, "保留人格");
      assert.deepEqual(reopenedService.runtimeForCharacter(role.id), builtinRuntime);

      // Phase 3: standalone .vrm import (preserves character portrait), single action, and action pack.
      const requiredVrmBones = [
        "hips", "spine", "head",
        "leftUpperLeg", "leftLowerLeg", "leftFoot",
        "rightUpperLeg", "rightLowerLeg", "rightFoot",
        "leftUpperArm", "leftLowerArm", "leftHand",
        "rightUpperArm", "rightLowerArm", "rightHand",
      ] as const;
      const vrmDoc = Buffer.from(
        JSON.stringify({
          asset: { version: "2.0" },
          nodes: requiredVrmBones.map((name) => ({ name })),
          buffers: [{ byteLength: portrait.length }],
          bufferViews: [{ buffer: 0, byteOffset: 0, byteLength: portrait.length }],
          images: [{ bufferView: 0, mimeType: "image/png" }],
          extensions: {
            VRMC_vrm: {
              specVersion: "1.0",
              meta: {
                name: "直导模型",
                version: "2.4.0",
                authors: ["模型师"],
                thumbnailImage: 0,
              },
              humanoid: {
                humanBones: Object.fromEntries(
                  requiredVrmBones.map((name, index) => [name, { node: index }]),
                ),
              },
            },
          },
        }),
        "utf8",
      );
      const jsonChunk = Buffer.concat([vrmDoc, Buffer.alloc((4 - (vrmDoc.length % 4)) % 4, 0x20)]);
      const binChunk = Buffer.concat([portrait, Buffer.alloc((4 - (portrait.length % 4)) % 4, 0x00)]);
      const glbHeader = Buffer.alloc(12);
      glbHeader.writeUInt32LE(0x46546c67, 0);
      glbHeader.writeUInt32LE(2, 4);
      glbHeader.writeUInt32LE(12 + 8 + jsonChunk.length + 8 + binChunk.length, 8);
      const jHead = Buffer.alloc(8);
      jHead.writeUInt32LE(jsonChunk.length, 0);
      jHead.writeUInt32LE(0x4e4f534a, 4);
      const bHead = Buffer.alloc(8);
      bHead.writeUInt32LE(binChunk.length, 0);
      bHead.writeUInt32LE(0x004e4942, 4);
      const standaloneVrm = join(directory, "standalone.vrm");
      await writeFile(standaloneVrm, Buffer.concat([glbHeader, jHead, jsonChunk, bHead, binChunk]));

      const portraitBeforeSwitch = db.fetchCharacter(original.id).packagePortraitAssetId;
      const importedVrmModel = await reopenedService.importModelFromVrm(
        standaloneVrm,
        randomUUID(),
        () => {},
      );
      assert.equal(importedVrmModel.name, "直导模型");
      assert.equal(importedVrmModel.version, "2.4.0");
      assert.ok(importedVrmModel.thumbnailAssetId);
      assert.equal(db.fetchCharacter(original.id).packagePortraitAssetId, portraitBeforeSwitch);
      assert.deepEqual(reopenedService.runtimeForCharacter(original.id), roundTripRuntime);

      const invalidMotion = join(directory, "broken.vrma");
      await writeFile(invalidMotion, "not-a-vrma-glb");
      await assert.rejects(
        reopenedService.importSingleAction({
          requestId: randomUUID(),
          name: "损坏动作",
          description: "格式无效",
          kind: "oneShot",
          motionPath: invalidMotion,
        }),
        /VRMA/,
      );

      const singleMotion = join(directory, "happy-jump.vrma");
      await writeFile(singleMotion, vrmaFixture("happy-jump"));
      failValidation = true;
      const singleAction = await reopenedService.importSingleAction({
        requestId: randomUUID(),
        name: "开心跳跃",
        description: "表达开心的原地跳跃",
        kind: "oneShot",
        layer: "body",
        motionPath: singleMotion,
      });
      failValidation = false;
      assert.equal(singleAction.name, "开心跳跃");
      db.setSharedAction(owner, packId, singleAction.id, true);
      const motion = reopenedService.runtimeForCharacter(owner).actions.find(a => a.id === singleAction.id)!.playback.motion;
      await rename(motion, motion + ".unavailable");
      try {
        assert.equal(reopenedService.actionLibrary(owner, packId).find(a => a.id === singleAction.id)?.available, false);
        assert.deepEqual(reopenedService.runtimeForCharacter(owner), assembledRuntime);
        db.setSharedAction(owner, packId, singleAction.id, false);
        assert.throws(() => reopenedService.changeAction(reopenedService.runtimeForCharacter(owner), { actionId: singleAction.id, enabled: true }), /缺失/);
      } finally {
        await rename(motion + ".unavailable", motion);
      }
      assert.equal(singleAction.referenceCount, 0);

      const actionPackZip = join(directory, "dance-pack.zip");
      await writeFile(
        actionPackZip,
        packageZip([
          {
            name: "manifest.json",
            data: JSON.stringify({
              formatVersion: 3,
              kind: "actions",
              name: "动作扩展集",
              version: "1.0.0",
              actions: [
                {
                  key: "pack-spin",
                  name: "扩展转圈",
                  description: "轻快转身",
                  playback: { kind: "oneShot", motion: "spin.vrma" },
                },
              ],
            }),
          },
          { name: "spin.vrma", data: vrmaFixture("pack-spin") },
        ]),
      );
      const packActions = await reopenedService.importActionPack(
        actionPackZip,
        randomUUID(),
        () => {},
      );
      assert.equal(packActions.length, 1);
      assert.equal(packActions[0]!.name, "扩展转圈");
      assert.equal(packActions[0]!.referenceCount, 0);
      assert.deepEqual(reopenedService.runtimeForCharacter(original.id), roundTripRuntime);

      const legacyBytes = realLegacyModel
        ? await readFile(realLegacyModel)
        : packGlb({
            asset: { version: "2.0" },
            extensions: { VRM: { meta: { title: "旧模型", licenseName: "CC_BY" } } },
          });
      const legacyPath = join(directory, "旧模型.vrm");
      await writeFile(legacyPath, legacyBytes);
      const beforeFailedConversion = db.listAssets().length;
      failValidation = true;
      await assert.rejects(reopenedService.importModelFromVrm(legacyPath, randomUUID(), () => {}), /bad VRM fixture/);
      failValidation = false;
      assert.equal(db.listAssets().length, beforeFailedConversion);
      assert.deepEqual(await readdir(join(directory, "package-staging")), []);

      const modelPhases: PackageProgress["phase"][] = [];
      const legacyModel = await reopenedService.importModelFromVrm(
        legacyPath, randomUUID(), ({ phase }) => modelPhases.push(phase),
      );
      assert.deepEqual(modelPhases, ["converting", "publishing"]);
      const convertedAsset = db.fetchAvatarModel(legacyModel.id).modelAssetId!;
      await readVrmMetadata(assets.resolveManagedPath(convertedAsset));
      assert.deepEqual(await readFile(legacyPath), legacyBytes);
      assert.equal(legacyModel.license, (await readLegacyVrmInfo(legacyPath))?.license);

      const legacyZip = join(directory, "legacy.zip");
      const legacyZipBytes = packageZip([
        { name: "manifest.json", data: JSON.stringify({
          formatVersion: 4, name: "旧模型角色", version: "1.0.0",
          model: "avatar.vrm", portrait: "portrait.png", actions: [],
        }) },
        { name: "avatar.vrm", data: legacyBytes },
        { name: "portrait.png", data: portrait },
      ]);
      await writeFile(legacyZip, legacyZipBytes);
      const packagePhases: PackageProgress["phase"][] = [];
      const legacyCharacter = await reopenedService.importCharacterFromPackage(
        legacyZip, randomUUID(), ({ phase }) => packagePhases.push(phase),
      );
      assert.deepEqual(packagePhases.slice(-3), ["checking", "converting", "publishing"]);
      await readVrmMetadata(reopenedService.runtimeForCharacter(legacyCharacter.id).model);
      assert.deepEqual(await readFile(legacyZip), legacyZipBytes);
      const exportedLegacy = join(directory, "legacy-export.zip");
      await reopenedService.exportCharacterToPackage(legacyCharacter.id, exportedLegacy);
      const roundTripLegacy = await reopenedService.importCharacterFromPackage(exportedLegacy, randomUUID(), () => {});
      await readVrmMetadata(reopenedService.runtimeForCharacter(roundTripLegacy.id).model);
      assert.equal(conversions, 2, "the exported package should already contain VRM 1.0");
      assert.deepEqual(await readdir(join(directory, "package-staging")), []);
      if (realLegacyModel) {
        const cancelRequestId = randomUUID();
        await assert.rejects(reopenedService.importModelFromVrm(legacyPath, cancelRequestId, ({ phase }) => {
          if (phase === "converting") reopenedService.cancel(cancelRequestId);
        }), { name: "AbortError" });
        assert.deepEqual(await readdir(join(directory, "package-staging")), []);
      }
      console.log(realLegacyModel ? "VRM 0.x Player conversion passed." : "VRM 0.x import and export transaction passed.");

      console.log(
        "Character package: clean installation, builtin offline images, repeat IDs, deduplication, reference deletion, rollback, cancellation and decoupled asset round-trip passed.",
      );
    } finally {
      db.close();
      await rm(directory, { recursive: true, force: true });
      app.quit();
    }
  })
  .catch((error) => {
    console.error(error);
    app.exit(1);
  });

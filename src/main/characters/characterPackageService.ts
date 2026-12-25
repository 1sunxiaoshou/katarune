import type { AvatarService } from "../avatar/avatarService";
import { applyCharacterChange } from "./applyCharacterChange";
import { z } from "zod";
import { createHash, randomUUID } from "node:crypto";
import { loadBodyLibrary, type BodyLibrary } from "./bodyLibrary";
import { copyFile, mkdir, mkdtemp, open, readFile, rename, rm, stat, writeFile } from "node:fs/promises";
import { readFileSync, copyFileSync, existsSync } from "node:fs";
import { join, extname, basename, dirname } from "node:path";
import { nativeImage } from "electron";
import {
  avatarModelSchema,
  type AvatarAction,
  type ActionLibrary,
  type AvatarModel,
} from "../../shared/characterAssets";
import type { Character } from "../../shared/ipc";
import {
  DEFAULT_PACKAGE_ID,
  characterPackageManifestSchema,
  type ActionPlayback,
  type CharacterPackage,
  type CharacterPackageManifest,
  type PackageAction,
  type RuntimeCharacterPackage,
  type PackageProgress,
  packageAnimationFiles,
  packageAudioFiles,
  packageSubtitleFiles,
  packageCameraFiles,
} from "../../shared/characterPackages";
import type { AssetService } from "../assets/assetService";
import {
  actionPlaybackResourcePaths,
  type StoredAvatarAction,
} from "../database/characterAssetRepository";
import type {
  DatabaseRuntime,
  ReadyAssetRegistration,
} from "../database/types";
import {
  copyAndHashFile,
  extractPackage,
  hashFile,
  parseActionPackManifest,
  parsePackageManifest,
  validateAudioFileHeader,
  validateCameraGlb,
  readImageHeader,
  validatePackageSrt,
  validateVrmaFile,
} from "./packageArchive";
import {
  withSharedActions,
  ACTION_BLEND_SECONDS,
  createRuntimeCharacterPackage,
  type RuntimeAssemblyAction,
} from "./runtimeCharacterPackage";
import { OperationRejected } from "../diagnostics/operationRejected";
import { readLegacyVrmInfo, readVrmMetadata } from "./vrmMetadata";
import { writePackageZip, type ZipWriteEntry } from "./zipWriter";

function bundleHashes(resources: readonly { path: string; sha256?: string | null }[]) {
  const hashes = new Map<string, string>();
  for (const { path, sha256 } of resources)
    if (sha256 && path.toLowerCase().endsWith(".bundle")) hashes.set(path, sha256);
  return hashes;
}

export class CharacterPackageService {
  private readonly jobs = new Map<string, AbortController>();
  private importing = false;
  private readonly leases = new Map<string, number>();
  retain(id: string): () => void {
    this.leases.set(id, (this.leases.get(id) ?? 0) + 1);
    return () => {
      const count = (this.leases.get(id) ?? 1) - 1;
      if (count) this.leases.set(id, count);
      else this.leases.delete(id);
    };
  }
  constructor(
    private readonly db: DatabaseRuntime,
    private readonly assets: AssetService,
    private readonly userData: string,
    private readonly builtinResources: string,
    private readonly validate: (
      pack: RuntimeCharacterPackage,
      signal: AbortSignal,
      convertedVrmPath?: string,
      onConverted?: () => void,
    ) => Promise<void>,
    private readonly player?: Pick<AvatarService,
      "status" | "beginPackageChange" | "switchPackage" | "updateAction" | "failDesktop">,
  ) {}

  private bodyLibrary?: BodyLibrary;

  async initialize(): Promise<void> {
    const manifest = characterPackageManifestSchema.parse(
      JSON.parse(
        readFileSync(join(this.builtinResources, "manifest.json"), "utf8"),
      ),
    );
    this.bodyLibrary = await loadBodyLibrary(join(dirname(this.builtinResources), "body-types"));
    const ids = z.record(z.string(), z.uuid()).parse(JSON.parse(
      readFileSync(join(this.builtinResources, "action-ids.json"), "utf8"),
    ));
    if (Object.keys(ids).length !== manifest.actions.length || manifest.actions.some(a => !ids[a.key]) || new Set(Object.values(ids)).size !== manifest.actions.length)
      throw new Error("默认包动作 ID 清单无效。");
    const actions = manifest.actions.map(a => ({ ...a, id: ids[a.key]! }));
    createRuntimeCharacterPackage({ id: DEFAULT_PACKAGE_ID, manifest, actions },
      path => join(this.builtinResources, path), this.bodyLibrary);
    const newAssets: ReadyAssetRegistration[] = [];
    const resources: { path: string; assetId: string }[] = [];
    for (const path of [manifest.portrait, manifest.thumbnail]) {
      if (!path) continue;
      const source = join(this.builtinResources, path);
      const bytes = readFileSync(source);
      const sha256 = await hashFile(source, new AbortController().signal);
      // A changed builtin image gets a new URL; historical portrait files remain immutable.
      const id = `${sha256.slice(0, 8)}-${sha256.slice(8, 12)}-4${sha256.slice(13, 16)}-8${sha256.slice(17, 20)}-${sha256.slice(20, 32)}`;
      const mimeType = readImageHeader(bytes).mime;
      copyFileSync(source, this.assets.resolveManagedPath(id));
      resources.push({ path, assetId: id });
      if (!newAssets.some((a) => a.id === id))
        newAssets.push({
          id,
          kind: "character_portrait",
          storageKey: id,
          mimeType,
          byteSize: bytes.length,
          sha256,
          originalName: basename(path),
        });
    }
    this.db.registerCharacterPackage({
      id: DEFAULT_PACKAGE_ID,
      builtin: true,
      sourceHash: null,
      manifest,
      portraitAssetId: resources[0]!.assetId,
      thumbnailAssetId: resources[1]?.assetId ?? null,
      resources,
      newAssets,
      actions,
    });
    this.db.upsertBuiltinAvatarModel({
      name: manifest.name,
      version: manifest.version,
      author: manifest.author ?? null,
      license: manifest.license ?? null,
      builtinPath: manifest.model,
      portraitAssetId: resources[0]!.assetId,
      thumbnailAssetId: resources[1]?.assetId ?? null,
      newAssets: [],
    });
    await mkdir(join(this.userData, "package-staging"), { recursive: true });
  }
  list(): CharacterPackage[] {
    return this.db.listCharacterPackages();
  }
  detail(id: string): CharacterPackage {
    const {
      resources: _r,
      sourceHash: _s,
      ...info
    } = this.db.fetchCharacterPackage(id);
    return info;
  }
  cancel(requestId: string): void {
    this.jobs.get(requestId)?.abort(new DOMException("导入已取消。", "AbortError"));
  }
  dispose(): void {
    for (const job of this.jobs.values()) job.abort();
  }
  remove(id: string): void {
    if (this.importing) throw new Error("正在导入角色包，请稍后删除。");
    if (this.leases.has(id)) throw new Error("角色包正在切换，请稍候再删除。");
    // The package owns its entries. Old custom combinations may still share the files.
    for (const assetId of this.db.deleteCharacterPackage(id)) {
      this.assets.removeExact(assetId);
    }
  }
  listModels(): AvatarModel[] {
    return this.db.listAvatarModels();
  }
  private bodyIds(base: RuntimeCharacterPackage) {
    const profile = base.bodyType && this.bodyLibrary?.profiles.get(base.bodyType);
    return new Set(profile?.actions.filter(a => a.interactive).map(a => a.id));
  }

  actionLibrary(characterId: string, packageId: string): ActionLibrary {
    this.checkSelection(characterId, packageId);
    const base = this.runtime(packageId);
    const body = this.bodyIds(base);
    const disabled = this.db.disabledActionKeys(characterId, packageId, base.bodyType);
    const controls = new Set(base.programActionIds);
    const items: ActionLibrary = base.actions.filter(a => !controls.has(a.id)).map(a => ({
      id: a.id, name: a.name, key: a.key, description: a.description,
      kind: a.playback.kind, source: body.has(a.id) ? "body" : "package",
      enabled: !(body.has(a.id) ? disabled.body.has(a.id) : disabled.pack.has(a.key)),
      available: actionPlaybackResourcePaths(a.playback).every(path => existsSync(path)),
    }));
    const enabled = new Set(this.db.enabledSharedActionIds(characterId));
    for (const action of this.db.listStoredAvatarActions()) items.push({
      id: action.id, key: action.key, name: action.name, description: action.description,
      kind: action.playback.kind, source: "shared", enabled: enabled.has(action.id), available: this.actionAvailable(action),
    });
    return items;
  }

  checkSelection(characterId: string, packageId: string) {
    const character = this.db.fetchCharacter(characterId);
    if (character.packageId !== packageId)
      throw new OperationRejected("ownership-mismatch", "当前形象已变更，请重新选择。");
  }

  deleteSharedAction(id: string, afterRelease: (cleanup: () => void) => void = cleanup => cleanup()) {
    if (this.importing || this.leases.size) throw new OperationRejected("operation-in-progress");
    const removed = this.db.deleteAvatarAction(id);
    afterRelease(() => {
      for (const assetId of removed) {
        try { this.assets.removeExact(assetId); }
        catch { /* Startup asset reconciliation retries orphan cleanup. */ }
      }
    });
  }
  async replaceCharacterPortrait(characterId: string, sourceFilePath: string): Promise<Character> {
    return this.replaceCharacterImage(characterId, sourceFilePath, "portrait");
  }
  clearCharacterPortrait(characterId: string): Character {
    for (const removedId of this.db.setCharacterCustomPortrait(characterId, null)) {
      this.assets.removeExact(removedId);
    }
    return this.db.fetchCharacter(characterId);
  }
  async replaceCharacterThumbnail(characterId: string, sourceFilePath: string): Promise<Character> {
    return this.replaceCharacterImage(characterId, sourceFilePath, "thumbnail");
  }
  clearCharacterThumbnail(characterId: string): Character {
    for (const removedId of this.db.setCharacterCustomThumbnail(characterId, null)) {
      this.assets.removeExact(removedId);
    }
    return this.db.fetchCharacter(characterId);
  }
  private async replaceCharacterImage(
    characterId: string,
    sourceFilePath: string,
    slot: "portrait" | "thumbnail",
  ): Promise<Character> {
    this.db.fetchCharacter(characterId);
    const info = await stat(sourceFilePath);
    if (!info.isFile() || info.size === 0 || info.size > 25 * 1024 ** 2) {
      throw new Error("图片大小必须在 1 字节到 25 MiB 之间。");
    }
    const bytes = await readFile(sourceFilePath);
    const mimeType = validatePortraitImageBytes(bytes, extname(sourceFilePath).toLowerCase());
    const sha256 = await hashFile(sourceFilePath, new AbortController().signal);
    const existing = await this.findExistingAssetByHash("character_portrait", sha256, new AbortController().signal);
    const assetId = existing?.id ?? randomUUID();
    let copied = false;
    if (!existing) {
      await copyFile(sourceFilePath, this.assets.resolveManagedPath(assetId));
      copied = true;
    }
    const registration: ReadyAssetRegistration = {
      id: assetId,
      kind: "character_portrait",
      storageKey: assetId,
      mimeType,
      byteSize: info.size,
      sha256,
      originalName: basename(sourceFilePath),
    };
    try {
      const removed =
        slot === "portrait"
          ? this.db.setCharacterCustomPortrait(characterId, registration)
          : this.db.setCharacterCustomThumbnail(characterId, registration);
      for (const id of removed) this.assets.removeExact(id);
      return this.db.fetchCharacter(characterId);
    } catch (error) {
      if (copied) this.assets.removeExact(assetId);
      throw error;
    }
  }
  private async findExistingAssetByHash(
    kind: ReadyAssetRegistration["kind"],
    sha256: string,
    signal: AbortSignal,
  ): Promise<{ id: string } | undefined> {
    const existing = this.db.listAssets();
    for (const candidate of existing.filter(
      (a) => a.status === "ready" && a.kind === kind && a.sha256 === sha256,
    )) {
      if (
        (await hashFile(
          this.assets.resolveManagedPath(candidate.id),
          signal,
        ).catch(() => null)) === sha256
      ) {
        return candidate;
      }
    }
    return undefined;
  }
  runtimeForCharacter(characterId: string): RuntimeCharacterPackage {
    const character = this.db.fetchCharacter(characterId);
    return this.runtime(character.packageId, characterId);
  }

  private actionAvailable(action: StoredAvatarAction) {
    return action.resources.every(r => existsSync(this.assets.resolveManagedPath(r.assetId)));
  }

  private toAssemblyAction(action: StoredAvatarAction): RuntimeAssemblyAction {
    const resources = new Map(action.resources.map(r => [r.path, r.assetId]));
    return {
      id: action.id, key: action.key, name: action.name, description: action.description,
      playback: action.playback,
      bundleHashes: bundleHashes(action.resources),
      resolvePath: file => {
        const assetId = resources.get(file);
        if (!assetId) throw new Error("角色动作资源引用已损坏。");
        return this.assets.resolveManagedPath(assetId);
      },
    };
  }

  // Exports and authoring always resolve the original package without a character.
  runtime(id: string, characterId?: string): RuntimeCharacterPackage {
    const pack = this.db.fetchCharacterPackage(id);
    const prefab = pack.manifest.model.endsWith(".prefab.bundle");
    const base = createRuntimeCharacterPackage(pack, file => {
      if (pack.builtin) return join(this.builtinResources, file);
      const resource = pack.resources.find(resource => resource.path === file);
      if (!resource) throw new Error("角色包资源引用已损坏。");
      if (prefab && file === pack.manifest.model) {
        const model = this.db.fetchAsset(resource.assetId);
        if (model.kind !== "character_prefab" || model.status !== "ready")
          throw new OperationRejected("resource-unavailable", "缺少已验证的原生人物模型。");
      }
      return this.assets.resolveManagedPath(resource.assetId);
    }, this.bodyLibrary, bundleHashes(pack.resources));
    return characterId ? this.withSelection(base, characterId) : base;
  }

  builtinTarget(base: RuntimeCharacterPackage, actionId: string) {
    const own = base.actions.find(a => a.id === actionId);
    if (!own || own.key.startsWith("shared-" + actionId)) return undefined;
    if (base.programActionIds?.includes(actionId)) throw new OperationRejected("operation-not-allowed");
    return base.bodyType && this.bodyIds(base).has(actionId)
      ? { bodyType: base.bodyType, actionId } : { actionKey: own.key };
  }

  // Patch an already resolved snapshot. Keep canonical order so the next start
  // sees the same package as a cold assembly and does not reload the model.
  changeAction(base: RuntimeCharacterPackage, { actionId, enabled }: { actionId: string; enabled: boolean }) {
    const existing = base.actions.find(a => a.id === actionId);
    if (base.programActionIds?.includes(actionId)) throw new OperationRejected("operation-not-allowed");
    if (existing && base.grants.actions.includes(existing.key) === enabled) return base;
    if (!existing && !enabled) return base;
    let actions = base.actions;
    const grants = new Set(base.grants.actions);
    if (!existing) {
      const shared = this.db.fetchAvatarAction(actionId);
      if (!this.actionAvailable(shared))
        throw new OperationRejected("resource-unavailable", "动作文件缺失，请重新导入。");
      actions = withSharedActions(base, [this.toAssemblyAction(shared)]).actions;
      const added = actions.pop()!;
      const index = actions.findIndex(a => a.key.startsWith("shared-" + a.id) && a.id > actionId);
      actions.splice(index < 0 ? actions.length : index, 0, added);
      grants.add(added.key);
    } else if (enabled) {
      if (!actionPlaybackResourcePaths(existing.playback).every(path => existsSync(path)))
        throw new OperationRejected("resource-unavailable");
      if (grants.size >= 256) throw new OperationRejected("operation-not-allowed", "请先停用其他动作。");
      grants.add(existing.key);
    } else {
      grants.delete(existing.key);
      if (existing.key.startsWith("shared-" + actionId)) actions = actions.filter(a => a.id !== actionId);
    }
    return { ...base, actions, grants: { ...base.grants,
      actions: actions.filter(a => grants.has(a.key)).map(a => a.key) } };
  }

  private withSelection(base: RuntimeCharacterPackage, characterId: string) {
    const body = this.bodyIds(base);
    const disabled = this.db.disabledActionKeys(characterId, base.id, base.bodyType);
    const ids = this.db.enabledSharedActionIds(characterId);
    const controls = new Set(base.programActionIds);
    const allowed = base.actions.filter(a => !controls.has(a.id) &&
      !(body.has(a.id) ? disabled.body.has(a.id) : disabled.pack.has(a.key)));
    const selected = new Map(this.db.listStoredAvatarActions(ids).map(action => [action.id, action]));
    const shared = ids.flatMap(id => {
      const action = selected.get(id);
      return action && this.actionAvailable(action) ? [this.toAssemblyAction(action)] : [];
    });
    return withSharedActions({ ...base, grants: { ...base.grants, actions: allowed.map(a => a.key) } }, shared);
  }

  async import(
    path: string,
    requestId: string,
    progress: (value: PackageProgress) => void,
  ): Promise<CharacterPackage> {
    if (this.importing) throw new Error("另一个角色包正在导入，请等待完成。");
    this.importing = true;
    const controller = new AbortController();
    this.jobs.set(requestId, controller);
    const signal = controller.signal;
    let stage: string | undefined;
    const copied: string[] = [];
    try {
      if ((await stat(path)).size > 1024 ** 3)
        throw new Error("ZIP 超过 1 GiB。");
      const sourceHash = await hashFile(path, signal);
      const installed = this.db.findCharacterPackageByHash(sourceHash);
      signal.throwIfAborted();
      if (installed) {
        return this.detail(installed.id);
      }
      const prepared = await this.prepareFullPackageImport(path, requestId, sourceHash, signal, progress);
      stage = prepared.stage;
      for (const asset of prepared.newAssets) {
        const file = prepared.resourceRows.find((r) => r.assetId === asset.id)!;
        copied.push(asset.id);
        await copyFile(
          join(stage, file.path),
          this.assets.resolveManagedPath(asset.id),
        );
      }
      signal.throwIfAborted();
      const portraitAssetId = prepared.resourceRows.find((r) => r.path === prepared.manifest.portrait)!.assetId;
      const thumbnailAssetId = prepared.manifest.thumbnail
        ? prepared.resourceRows.find((r) => r.path === prepared.manifest.thumbnail)!.assetId
        : null;
      if (this.leases.has(prepared.packageId)) throw new OperationRejected("operation-in-progress");
      const active = this.player?.status.binding?.characterId;
      const character = active ? this.db.fetchCharacter(active) : undefined;
      const replacing = character?.packageId === prepared.packageId;
      const previous = replacing && active ? this.runtime(prepared.packageId, active) : undefined;
      const persist = () => this.db.registerCharacterPackage({
        id: prepared.packageId,
        builtin: false,
        sourceHash,
        manifest: prepared.manifest,
        resources: prepared.resourceRows,
        newAssets: prepared.newAssets,
        actions: prepared.actions,
        portraitAssetId,
        thumbnailAssetId,
      });
      let removed: string[];
      if (previous && active && this.player) {
        const candidate = createRuntimeCharacterPackage(
          { id: prepared.packageId, manifest: prepared.manifest, actions: prepared.actions },
          file => this.assets.resolveManagedPath(prepared.resourceRows.find(r => r.path === file)!.assetId),
          this.bodyLibrary, prepared.bundleHashes,
        );
        const release = this.retain(prepared.packageId);
        try {
          removed = await applyCharacterChange(this.db, this.player, active, previous,
            this.withSelection(candidate, active), persist, undefined, signal);
        } finally { release(); }
      } else removed = persist();
      copied.length = 0;
      for (const id of removed) this.assets.removeExact(id);
      return this.detail(prepared.packageId);
    } finally {
      for (const id of copied) this.assets.removeExact(id);
      if (stage) await rm(stage, { recursive: true, force: true });
      this.jobs.delete(requestId);
      this.importing = false;
    }
  }
  async importCharacterFromPackage(
    path: string,
    requestId: string,
    progress: (value: PackageProgress) => void,
  ): Promise<Character> {
    const pack = await this.import(path, requestId, progress);
    return this.db.createCharacter({
      name: pack.manifest.name.trim().slice(0, 50).replace(/[\uD800-\uDBFF]$/, ""),
      systemPrompt: pack.manifest.persona ?? "",
      modelConfigId: null,
      speechModelConfigId: null,
      speechVoice: null,
      useDefaultSpeechModel: true,
      useDefaultSpeechVoice: true,
    }, undefined, pack.id);
  }

  async exportCharacterToPackage(
    characterId: string,
    destinationPath: string,
    signal?: AbortSignal,
  ): Promise<void> {
    const character = this.db.fetchCharacter(characterId);
    const pack = this.db.fetchCharacterPackage(character.packageId);
    const model = pack.manifest;
    const runtime = this.runtime(pack.id);
    const effectivePortraitAssetId = character.packagePortraitAssetId;
    const effectiveThumbnailAssetId =
      character.customThumbnailAssetId ??
      (character.customPortraitAssetId ? null : character.packageThumbnailAssetId);

    const resolveImageEntry = (
      assetId: string | null | undefined,
      baseName: "portrait" | "thumbnail",
    ): { zipPath: string; filePath: string } | null => {
      if (!assetId) return null;
      const asset = this.db.fetchAsset(assetId);
      const ext = extensionFromImageMime(asset.mimeType);
      return {
        zipPath: `avatar/${baseName}${ext}`,
        filePath: this.assets.resolveManagedPath(assetId),
      };
    };

    let portraitEntry = resolveImageEntry(effectivePortraitAssetId, "portrait");
    if (!portraitEntry) {
      const fallback = join(this.builtinResources, "avatar/portrait.png");
      if (!existsSync(fallback)) {
        throw new Error("当前角色缺少立绘，无法导出角色包。");
      }
      portraitEntry = { zipPath: "avatar/portrait.png", filePath: fallback };
    }
    const thumbnailEntry =
      effectiveThumbnailAssetId && effectiveThumbnailAssetId !== effectivePortraitAssetId
        ? resolveImageEntry(effectiveThumbnailAssetId, "thumbnail")
        : null;

    const exportedModel = runtime.prefab ? "avatar/model.prefab.bundle" : "avatar/model.vrm";
    const entries: ZipWriteEntry[] = [
      { name: exportedModel, filePath: runtime.model },
      { name: portraitEntry.zipPath, filePath: portraitEntry.filePath },
    ];
    if (thumbnailEntry) {
      entries.push({ name: thumbnailEntry.zipPath, filePath: thumbnailEntry.filePath });
    }

    const manifestActions: PackageAction[] = [];
    const resourceMap = new Map(pack.resources.map(resource => [resource.path, resource.assetId]));
    for (const action of pack.actions) {
      const mapResourceFile = (relativePath: string, targetBase: string): string => {
        const sourcePath = pack.builtin
          ? join(this.builtinResources, relativePath)
          : (() => {
              const assetId = resourceMap.get(relativePath);
              if (!assetId) throw new Error("动作资源引用已损坏，无法导出。");
              return this.assets.resolveManagedPath(assetId);
            })();
        const ext = extname(relativePath).toLowerCase() || ".bin";
        const zipPath = `actions/${action.key}/${targetBase}${ext}`;
        entries.push({ name: zipPath, filePath: sourcePath });
        return zipPath;
      };

      let exportedPlayback: ActionPlayback;
      if (action.playback.kind === "performance") {
        exportedPlayback = {
          ...action.playback,
          motion: mapResourceFile(action.playback.motion, "motion"),
          ...(action.playback.audio
            ? { audio: mapResourceFile(action.playback.audio, "audio") }
            : {}),
          ...(action.playback.subtitles
            ? { subtitles: mapResourceFile(action.playback.subtitles, "subtitles") }
            : {}),
          ...(action.playback.camera?.kind === "track"
            ? {
                camera: {
                  ...action.playback.camera,
                  file: mapResourceFile(action.playback.camera.file, "camera"),
                },
              }
            : {}),
        };
      } else if (action.playback.kind === "loop") {
        exportedPlayback = {
          ...action.playback,
          motion: mapResourceFile(action.playback.motion, "motion"),
          ...(action.playback.enter
            ? { enter: mapResourceFile(action.playback.enter, "enter") }
            : {}),
          ...(action.playback.exit
            ? { exit: mapResourceFile(action.playback.exit, "exit") }
            : {}),
          ...(action.playback.reference
            ? { reference: mapResourceFile(action.playback.reference, "reference") }
            : {}),
        };
      } else {
        exportedPlayback = {
          ...action.playback,
          motion: mapResourceFile(action.playback.motion, "motion"),
          ...(action.playback.reference
            ? { reference: mapResourceFile(action.playback.reference, "reference") }
            : {}),
        };
      }

      manifestActions.push({
        key: action.key,
        name: action.name,
        description: action.description,
        playback: exportedPlayback,
      });
    }

    const manifest = characterPackageManifestSchema.parse({
      formatVersion: 4,
      name: character.name,
      version: /^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$/.test(model.version)
        ? model.version
        : "1.0.0",
      ...(model.author ? { author: model.author } : {}),
      ...(model.license ? { license: model.license } : {}),
      ...(character.systemPrompt.length > 0 ? { persona: character.systemPrompt } : {}),
      portrait: portraitEntry.zipPath,
      ...(thumbnailEntry ? { thumbnail: thumbnailEntry.zipPath } : {}),
      model: exportedModel,
      native: model.native ? { ...model.native, packageId: randomUUID() } : undefined,
      bodyType: model.bodyType,
      entrance: model.entrance,
      actions: manifestActions,
      expressions: runtime.expressions,
      aiExpressions: model.aiExpressions,
      body: model.body,
      bindings: model.bindings,
      idle: model.idle,
    });
    entries.unshift({
      name: "manifest.json",
      data: JSON.stringify(manifest, null, 2),
    });

    await writePackageZip(
      entries,
      destinationPath,
      join(this.userData, "package-staging"),
      signal,
    );
  }
  private async prepareFullPackageImport(
    path: string,
    requestId: string,
    _sourceHash: string,
    signal: AbortSignal,
    progress: (value: PackageProgress) => void,
  ): Promise<{
    stage: string;
    packageId: string;
    manifest: CharacterPackageManifest;
    newAssets: ReadyAssetRegistration[];
    resourceRows: { path: string; assetId: string }[];
    bundleHashes: Map<string, string>;
    actions: CharacterPackage["actions"];
  }> {
      const stage = await mkdtemp(join(this.userData, "package-staging", "import-"));
      try {
      const files = await extractPackage(path, stage, signal, (files) =>
        progress({ requestId, phase: "extracting", files }),
      );
      progress({ requestId, phase: "checking", files: files.length });
      const manifestPath = join(stage, "manifest.json");
      if ((await stat(manifestPath)).size > 1024 ** 2)
        throw new Error("清单超过 1 MiB。");
      const manifest = parsePackageManifest(
        new TextDecoder("utf-8", { fatal: true }).decode(
          await readFile(manifestPath),
        ),
      );
      const references = new Map<
        string,
        "character_portrait" | "character_vrm" | "character_prefab" | "character_animation" | "character_audio" | "character_subtitle" | "character_camera"
      >();
      const add = (
        path: string,
        kind: "character_portrait" | "character_vrm" | "character_prefab" | "character_animation" | "character_audio" | "character_subtitle" | "character_camera",
      ) => {
        if (references.has(path) && references.get(path) !== kind)
          throw new Error("同一文件不能用作不同资源类型。");
        references.set(path, kind);
      };
      add(manifest.portrait, "character_portrait");
      if (manifest.thumbnail) add(manifest.thumbnail, "character_portrait");
      add(manifest.model, manifest.model.endsWith(".prefab.bundle") ? "character_prefab" : "character_vrm");
      for (const file of packageAnimationFiles(manifest)) add(file, "character_animation");
      for (const file of packageAudioFiles(manifest)) add(file, "character_audio");
      for (const file of packageSubtitleFiles(manifest)) add(file, "character_subtitle");
      for (const file of packageCameraFiles(manifest)) add(file, "character_camera");
      const newAssets: ReadyAssetRegistration[] = [];
      const resourceRows: { path: string; assetId: string }[] = [];
      const hashes = new Map<string, string>();
      const recordAsset = async (
        file: string,
        kind: ReadyAssetRegistration["kind"],
        size: number,
        mimeType: string,
      ) => {
        const sha256 = await hashFile(join(stage, file), signal);
        if (kind === "character_animation" && file.toLowerCase().endsWith(".bundle")) hashes.set(file, sha256);
        const shared = newAssets.find((a) => a.kind === kind && a.sha256 === sha256)
          ?? await this.findExistingAssetByHash(kind, sha256, signal);
        const id = shared?.id ?? randomUUID();
        if (!shared) {
          newAssets.push({
            id,
            storageKey: id,
            kind,
            mimeType,
            byteSize: size,
            sha256,
            originalName: basename(file),
          });
        }
        resourceRows.push({ path: file, assetId: id });
      };
      let legacyVrm: Awaited<ReturnType<typeof readLegacyVrmInfo>> = null;
      for (const [file, kind] of references) {
        signal.throwIfAborted();
        if (!files.includes(file)) throw new Error(`资源不存在：${file}`);
        const source = join(stage, file);
        const size = (await stat(source)).size;
        if (
          size === 0 ||
          size >
            (kind === "character_portrait"
              ? 25
              : kind === "character_subtitle"
                ? 1
                : kind === "character_camera"
                  ? 16
                : kind === "character_vrm" || kind === "character_prefab"
                  ? 512
                  : 128) *
              1024 ** 2
        )
          throw new Error(`资源大小不符合限制：${file}`);
        const extension = extname(file).toLowerCase();
        let mimeType = "model/gltf-binary";
        if (kind === "character_portrait") {
          mimeType = readPortraitMime(await readFile(source), extension);
        } else if (kind === "character_camera") {
          if (extension !== ".glb") throw new Error("舞蹈镜头仅支持 glTF 2.0 GLB 文件。");
        } else if (kind === "character_audio") {
          mimeType = ({ ".wav": "audio/wav", ".mp3": "audio/mpeg", ".ogg": "audio/ogg", ".flac": "audio/flac",
            ".aif": "audio/aiff", ".aiff": "audio/aiff", ".aac": "audio/aac", ".m4a": "audio/mp4" } as Record<string, string>)[extension]
            ?? "application/octet-stream";
        } else if (kind === "character_subtitle") {
          if (extension !== ".srt") throw new Error("舞蹈字幕仅支持 SRT 文件。");
          mimeType = "application/x-subrip";
        } else if ((kind === "character_animation" || kind === "character_prefab") && extension === ".bundle") {
          mimeType = "application/vnd.unity.assetbundle";
        } else if (extension !== (kind === "character_vrm" ? ".vrm" : ".vrma"))
          throw new Error("模型或动画扩展名不支持。");
        if (kind === "character_vrm") {
          legacyVrm = await readLegacyVrmInfo(source);
          if (legacyVrm) continue;
        }
        await recordAsset(file, kind, size, mimeType);
      }
      const previous = manifest.native && this.db.listCharacterPackages().find(p =>
        !p.builtin && p.manifest.native?.packageId === manifest.native?.packageId);
      signal.throwIfAborted();
      const packageId = previous?.id ?? randomUUID();
      const actions = manifest.actions.map(a => ({
        ...a, id: previous?.actions.find(old => old.key === a.key)?.id ?? randomUUID(),
      }));
      const runtimePack = createRuntimeCharacterPackage(
        { id: packageId, manifest, actions },
        (file) => join(stage, file),
        this.bodyLibrary, hashes,
      );
      if (legacyVrm) {
        const convertedVrmPath = join(await mkdtemp(join(stage, "converted-")), basename(manifest.model));
        progress({ requestId, phase: "converting", files: files.length });
        await this.validate(runtimePack, signal, convertedVrmPath);
        const { size, mimeType } = await this.validateResourceFile(
          convertedVrmPath, manifest.model, "character_vrm",
        );
        await readVrmMetadata(convertedVrmPath);
        signal.throwIfAborted();
        await rename(convertedVrmPath, join(stage, manifest.model));
        await recordAsset(manifest.model, "character_vrm", size, mimeType);
        if (legacyVrm.license && !manifest.license) manifest.license = legacyVrm.license;
      }
      signal.throwIfAborted();
      progress({ requestId, phase: "publishing", files: files.length });
      return { stage, packageId, manifest, newAssets, resourceRows, actions, bundleHashes: hashes };
      } catch (error) {
        await rm(stage, { recursive: true, force: true });
        throw error;
      }
  }

  private async validateResourceFile(
    source: string,
    logicalPath: string,
    kind:
      | "character_portrait"
      | "character_vrm"
      | "character_animation"
      | "character_audio"
      | "character_subtitle"
      | "character_camera",
  ): Promise<{ size: number; mimeType: string }> {
    const info = await stat(source);
    const size = info.size;
    if (
      !info.isFile() ||
      size === 0 ||
      size >
        (kind === "character_portrait"
          ? 25
          : kind === "character_subtitle"
            ? 1
            : kind === "character_camera"
              ? 16
              : kind === "character_vrm"
                ? 512
                : 128) *
          1024 ** 2
    ) {
      throw new OperationRejected("invalid-input", "所选资源为空或超过大小限制，请检查文件。");
    }
    const extension = extname(logicalPath).toLowerCase();
    let mimeType = "model/gltf-binary";
    if (kind === "character_portrait") {
      mimeType = validatePortraitImageBytes(await readFile(source), extension);
    } else if (kind === "character_camera") {
      if (extension !== ".glb") throw new OperationRejected("unsupported-media", "舞蹈镜头仅支持 glTF 2.0 GLB 文件。");
      validateCameraGlb(await readFile(source));
    } else if (kind === "character_audio") {
      await validateAudioFileHeader(source, extension);
      mimeType =
        (
          {
            ".wav": "audio/wav",
            ".mp3": "audio/mpeg",
            ".ogg": "audio/ogg",
            ".flac": "audio/flac",
            ".aif": "audio/aiff",
            ".aiff": "audio/aiff",
            ".aac": "audio/aac",
            ".m4a": "audio/mp4",
          } as Record<string, string>
        )[extension] ?? "application/octet-stream";
    } else if (kind === "character_subtitle") {
      if (extension !== ".srt") throw new OperationRejected("unsupported-media", "舞蹈字幕仅支持 SRT 文件。");
      validatePackageSrt(await readFile(source));
      mimeType = "application/x-subrip";
    } else if (kind === "character_animation" && extension === ".bundle") {
      const handle = await open(source, "r");
      try {
        const header = Buffer.alloc(8);
        const { bytesRead } = await handle.read(header, 0, header.length, 0);
        if (bytesRead !== 8 || !header.equals(Buffer.from("UnityFS\0", "ascii"))) {
          throw new OperationRejected("unsupported-media", "动作文件不是有效的 Unity .bundle，请从 Unity 重新导出。");
        }
      } finally {
        await handle.close();
      }
      mimeType = "application/vnd.unity.assetbundle";
    } else if (kind === "character_animation" && extension === ".vrma") {
      await validateVrmaFile(source, size);
    } else if (extension !== (kind === "character_vrm" ? ".vrm" : ".vrma")) {
      throw new OperationRejected("unsupported-media", "所选模型或动画的文件格式不受支持。");
    }
    return { size, mimeType };
  }

  private async stageResourceAsset(input: {
    sourcePath: string;
    logicalPath: string;
    kind:
      | "character_portrait"
      | "character_vrm"
      | "character_animation"
      | "character_audio"
      | "character_subtitle"
      | "character_camera";
    signal: AbortSignal;
    newAssets: ReadyAssetRegistration[];
    pendingCopies: { sourcePath: string; assetId: string }[];
  }): Promise<{ path: string; assetId: string }> {
    const { size, mimeType } = await this.validateResourceFile(
      input.sourcePath,
      input.logicalPath,
      input.kind,
    );
    const sha256 = await hashFile(input.sourcePath, input.signal);
    const shared =
      input.newAssets.find((a) => a.kind === input.kind && a.sha256 === sha256) ??
      (await this.findExistingAssetByHash(input.kind, sha256, input.signal));
    const assetId = shared?.id ?? randomUUID();
    if (!shared) {
      input.newAssets.push({
        id: assetId,
        storageKey: assetId,
        kind: input.kind,
        mimeType,
        byteSize: size,
        sha256,
        originalName: basename(input.sourcePath),
      });
      input.pendingCopies.push({ sourcePath: input.sourcePath, assetId });
    }
    return { path: input.logicalPath, assetId };
  }

  async importModelFromVrm(
    sourcePath: string,
    requestId: string,
    progress: (value: PackageProgress) => void,
  ): Promise<AvatarModel> {
    if (this.importing) {
      throw new OperationRejected("operation-in-progress", "另一个导入任务正在进行，请等待完成。");
    }
    if (extname(sourcePath).toLowerCase() !== ".vrm") {
      throw new OperationRejected("unsupported-media", "仅支持导入 .vrm 格式的模型文件。");
    }
    this.importing = true;
    const controller = new AbortController();
    this.jobs.set(requestId, controller);
    const signal = controller.signal;
    const copied: string[] = [];
    let stage: string | undefined;
    try {
      let filePath = sourcePath;
      let resource = await this.validateResourceFile(sourcePath, sourcePath, "character_vrm");
      const legacyVrm = await readLegacyVrmInfo(sourcePath);
      if (legacyVrm) {
        stage = await mkdtemp(join(this.userData, "package-staging", "vrm-"));
        filePath = join(stage, basename(sourcePath));
        progress({ requestId, phase: "converting", files: 1 });
        await this.validate({
          descriptorVersion: 1,
          id: randomUUID(),
          version: "1.0.0",
          model: sourcePath,
          idle: { variations: [] },
          actions: [],
          expressions: [],
          grants: { actions: [], expressions: [] },
          bindings: [],
        }, signal, filePath);
        resource = await this.validateResourceFile(filePath, sourcePath, "character_vrm");
      }
      const metadata = await readVrmMetadata(filePath);
      const { size, mimeType } = resource;
      signal.throwIfAborted();
      progress({ requestId, phase: "publishing", files: 1 });

      const sizeMatchedCandidates = this.db
        .listAssets()
        .filter(
          (asset) =>
            asset.status === "ready" &&
            asset.kind === "character_vrm" &&
            asset.byteSize === size,
        );
      const newAssets: ReadyAssetRegistration[] = [];
      let vrmSha256: string;
      let modelAssetId: string;
      if (sizeMatchedCandidates.length > 0) {
        vrmSha256 = await hashFile(filePath, signal);
        let reusedAssetId: string | null = null;
        for (const candidate of sizeMatchedCandidates) {
          if (candidate.sha256 !== vrmSha256) continue;
          const existingInfo = await stat(
            this.assets.resolveManagedPath(candidate.id),
          ).catch(() => null);
          if (existingInfo?.isFile() && existingInfo.size === size) {
            reusedAssetId = candidate.id;
            break;
          }
        }
        if (reusedAssetId) {
          modelAssetId = reusedAssetId;
        } else {
          modelAssetId = randomUUID();
          copied.push(modelAssetId);
          await copyFile(filePath, this.assets.resolveManagedPath(modelAssetId));
          newAssets.push({
            id: modelAssetId,
            storageKey: modelAssetId,
            kind: "character_vrm",
            mimeType,
            byteSize: size,
            sha256: vrmSha256,
            originalName: basename(filePath),
          });
        }
      } else {
        modelAssetId = randomUUID();
        copied.push(modelAssetId);
        vrmSha256 = await copyAndHashFile(
          filePath,
          this.assets.resolveManagedPath(modelAssetId),
          signal,
        );
        newAssets.push({
          id: modelAssetId,
          storageKey: modelAssetId,
          kind: "character_vrm",
          mimeType,
          byteSize: size,
          sha256: vrmSha256,
          originalName: basename(filePath),
        });
      }

      let thumbnailAssetId: string | null = null;
      if (metadata.thumbnail) {
        try {
          const decoded = nativeImage.createFromBuffer(metadata.thumbnail.bytes);
          const dims = decoded.getSize();
          if (!decoded.isEmpty() && dims.width >= 1 && dims.height >= 1) {
            const thumbSha = createHash("sha256")
              .update(metadata.thumbnail.bytes)
              .digest("hex");
            const existingThumb = await this.findExistingAssetByHash(
              "character_portrait",
              thumbSha,
              signal,
            );
            const resolvedThumbId = existingThumb?.id ?? randomUUID();
            if (!existingThumb) {
              copied.push(resolvedThumbId);
              await writeFile(
                this.assets.resolveManagedPath(resolvedThumbId),
                metadata.thumbnail.bytes,
              );
              const thumbExt = extensionFromImageMime(metadata.thumbnail.mimeType);
              newAssets.push({
                id: resolvedThumbId,
                storageKey: resolvedThumbId,
                kind: "character_portrait",
                mimeType: metadata.thumbnail.mimeType,
                byteSize: metadata.thumbnail.bytes.byteLength,
                sha256: thumbSha,
                originalName: `thumbnail${thumbExt}`,
              });
            }
            thumbnailAssetId = resolvedThumbId;
          }
        } catch {
          // Ignore invalid embedded thumbnail.
        }
      }

      signal.throwIfAborted();
      const stored = this.db.registerAvatarModel({
        name: metadata.name,
        version: metadata.version,
        author: metadata.author,
        license: legacyVrm?.license ?? metadata.license,
        modelAssetId,
        portraitAssetId: null,
        thumbnailAssetId,
        sourceHash: vrmSha256,
        newAssets,
      });
      copied.length = 0;
      const { modelAssetId: _m, builtinPath: _b, sourceHash: _s, ...model } = stored;
      return avatarModelSchema.parse(model);
    } finally {
      for (const id of copied) this.assets.removeExact(id);
      this.jobs.delete(requestId);
      this.importing = false;
      if (stage) await rm(stage, { recursive: true, force: true });
    }
  }

  async importActionPack(
    path: string,
    requestId: string,
    progress: (value: PackageProgress) => void,
  ): Promise<AvatarAction[]> {
    if (this.importing) throw new Error("另一个导入任务正在进行，请等待完成。");
    this.importing = true;
    const controller = new AbortController();
    this.jobs.set(requestId, controller);
    const signal = controller.signal;
    let stage: string | undefined;
    const copied: string[] = [];
    try {
      if ((await stat(path)).size > 1024 ** 3) {
        throw new Error("ZIP 超过 1 GiB。");
      }
      stage = await mkdtemp(join(this.userData, "package-staging", "action-pack-"));
      const files = await extractPackage(path, stage, signal, (count) =>
        progress({ requestId, phase: "extracting", files: count }),
      );
      const manifestPath = join(stage, "manifest.json");
      if (!files.includes("manifest.json")) {
        throw new Error("动作包缺少 manifest.json。");
      }
      if ((await stat(manifestPath)).size > 1024 ** 2) {
        throw new Error("清单超过 1 MiB。");
      }
      const manifest = parseActionPackManifest(
        new TextDecoder("utf-8", { fatal: true }).decode(await readFile(manifestPath)),
      );
      const references = new Map<
        string,
        "character_animation" | "character_audio" | "character_subtitle" | "character_camera"
      >();
      const addRef = (
        filePath: string,
        kind: "character_animation" | "character_audio" | "character_subtitle" | "character_camera",
      ) => {
        if (references.has(filePath) && references.get(filePath) !== kind) {
          throw new Error("同一文件不能用作不同资源类型。");
        }
        references.set(filePath, kind);
      };
      for (const file of packageAnimationFiles(manifest)) addRef(file, "character_animation");
      for (const file of packageAudioFiles(manifest)) addRef(file, "character_audio");
      for (const file of packageSubtitleFiles(manifest)) addRef(file, "character_subtitle");
      for (const file of packageCameraFiles(manifest)) addRef(file, "character_camera");
      const allowed = new Set(["manifest.json", "LICENSE.txt", "CREDITS.txt", ...references.keys()]);
      if (files.some((file) => !allowed.has(file))) {
        throw new Error("动作包包含清单未引用的额外文件。");
      }

      const newAssets: ReadyAssetRegistration[] = [];
      const pendingCopies: { sourcePath: string; assetId: string }[] = [];
      const resourceMap = new Map<string, string>();
      for (const [filePath, kind] of references) {
        signal.throwIfAborted();
        if (!files.includes(filePath)) {
          throw new Error(`资源不存在：${filePath}`);
        }
        const staged = await this.stageResourceAsset({
          sourcePath: join(stage, filePath),
          logicalPath: filePath,
          kind,
          signal,
          newAssets,
          pendingCopies,
        });
        resourceMap.set(filePath, staged.assetId);
      }

      signal.throwIfAborted();
      progress({ requestId, phase: "publishing", files: files.length });

      for (const pending of pendingCopies) {
        copied.push(pending.assetId);
        await copyFile(pending.sourcePath, this.assets.resolveManagedPath(pending.assetId));
      }
      signal.throwIfAborted();

      const registered = this.db.registerImportedActionPack({
        sourceLabel: manifest.name,
        newAssets,
        actions: manifest.actions.map((action) => ({
          key: action.key,
          name: action.name,
          description: action.description,
          playback: { ...action.playback, blendSeconds: ACTION_BLEND_SECONDS },
          resources: actionPlaybackResourcePaths(action.playback).map((filePath) => ({
            path: filePath,
            assetId: resourceMap.get(filePath)!,
          })),
        })),
      });
      copied.length = 0;
      return registered;
    } finally {
      for (const id of copied) this.assets.removeExact(id);
      if (stage) await rm(stage, { recursive: true, force: true });
      this.jobs.delete(requestId);
      this.importing = false;
    }
  }

  async importSingleAction(
    input: {
      requestId: string;
      name: string;
      description: string;
      kind: "oneShot" | "loop" | "performance";
      layer?: "body" | "upperBody" | "head";
      motionPath: string;
      enterPath?: string;
      exitPath?: string;
      audioPath?: string;
      subtitlesPath?: string;
      cameraPath?: string;
    },
    progress?: (value: PackageProgress) => void,
  ): Promise<AvatarAction> {
    if (this.importing) throw new Error("另一个导入任务正在进行，请等待完成。");
    this.importing = true;
    const controller = new AbortController();
    this.jobs.set(input.requestId, controller);
    const signal = controller.signal;
    const copied: string[] = [];
    try {
      const newAssets: ReadyAssetRegistration[] = [];
      const pendingCopies: { sourcePath: string; assetId: string }[] = [];
      const sourceByLogical = new Map<string, string>();
      const resourceByLogical = new Map<string, string>();

      const addFile = async (
        sourcePath: string,
        slotName: string,
        kind:
          | "character_animation"
          | "character_audio"
          | "character_subtitle"
          | "character_camera",
      ): Promise<string> => {
        const ext = extname(sourcePath).toLowerCase();
        const logicalPath = `actions/${slotName}${ext}`;
        const staged = await this.stageResourceAsset({
          sourcePath,
          logicalPath,
          kind,
          signal,
          newAssets,
          pendingCopies,
        });
        sourceByLogical.set(logicalPath, sourcePath);
        resourceByLogical.set(logicalPath, staged.assetId);
        return logicalPath;
      };

      const motionLogical = await addFile(input.motionPath, "motion", "character_animation");
      const blendSeconds = ACTION_BLEND_SECONDS;
      let playback: ActionPlayback;
      if (input.kind === "performance") {
        const audioLogical = input.audioPath
          ? await addFile(input.audioPath, "audio", "character_audio")
          : undefined;
        const subtitlesLogical = input.subtitlesPath
          ? await addFile(input.subtitlesPath, "subtitles", "character_subtitle")
          : undefined;
        const cameraLogical = input.cameraPath
          ? await addFile(input.cameraPath, "camera", "character_camera")
          : undefined;
        playback = {
          kind: "performance",
          motion: motionLogical,
          layer: "body",
          blending: "override",
          blendSeconds,
          ...(audioLogical ? { audio: audioLogical } : {}),
          ...(subtitlesLogical ? { subtitles: subtitlesLogical } : {}),
          ...(cameraLogical ? { camera: { kind: "track", file: cameraLogical } } : {}),
        };
      } else {
        const layer = input.layer ?? "body";
        const blending = layer === "head" ? "additive" : "override";
        if (input.kind === "loop") {
          const enterLogical = input.enterPath
            ? await addFile(input.enterPath, "enter", "character_animation")
            : undefined;
          const exitLogical = input.exitPath
            ? await addFile(input.exitPath, "exit", "character_animation")
            : undefined;
          playback = {
            kind: "loop",
            motion: motionLogical,
            layer,
            blending,
            blendSeconds,
            ...(enterLogical ? { enter: enterLogical } : {}),
            ...(exitLogical ? { exit: exitLogical } : {}),
          };
        } else {
          playback = {
            kind: "oneShot",
            motion: motionLogical,
            layer,
            blending,
            blendSeconds,
          };
        }
      }

      const key = slugifyActionKey(input.name, input.motionPath);
      signal.throwIfAborted();
      progress?.({ requestId: input.requestId, phase: "publishing", files: sourceByLogical.size });

      for (const pending of pendingCopies) {
        copied.push(pending.assetId);
        const hash = await copyAndHashFile(pending.sourcePath, this.assets.resolveManagedPath(pending.assetId), signal);
        if (hash !== newAssets.find(asset => asset.id === pending.assetId)?.sha256)
          throw new OperationRejected("invalid-input", "文件在导入时发生了变化，请重新选择。");
      }
      signal.throwIfAborted();

      const registered = this.db.registerImportedActionPack({
        sourceLabel: "手动导入",
        newAssets,
        actions: [
          {
            key,
            name: input.name,
            description: input.description,
            playback,
            resources: actionPlaybackResourcePaths(playback).map((filePath) => ({
              path: filePath,
              assetId: resourceByLogical.get(filePath)!,
            })),
          },
        ],
      });
      copied.length = 0;
      return registered[0]!;
    } finally {
      for (const id of copied) this.assets.removeExact(id);
      this.jobs.delete(input.requestId);
      this.importing = false;
    }
  }
}

function slugifyActionKey(name: string, motionPath: string): string {
  const fromName = name
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "");
  const fromFile = basename(motionPath, extname(motionPath))
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "");
  const chosen = fromName || fromFile || "action";
  return chosen.slice(0, 64).replace(/-+$/g, "") || "action";
}

function readPortraitMime(bytes: Buffer, extension: string): string {
  const header = readImageHeader(bytes);
  if (
    header.width < 1 ||
    header.height < 1 ||
    header.width > 4096 ||
    header.height > 4096
  ) {
    throw new Error("图片宽高必须不超过 4096。");
  }
  const expectedByExt: Record<string, string> = {
    ".png": "image/png",
    ".jpg": "image/jpeg",
    ".jpeg": "image/jpeg",
    ".webp": "image/webp",
  };
  const expected = expectedByExt[extension];
  if (!expected || expected !== header.mime) {
    throw new Error("图片格式不匹配或无法解码。");
  }
  return header.mime;
}

function validatePortraitImageBytes(bytes: Buffer, extension: string): string {
  const mime = readPortraitMime(bytes, extension);
  const decoded = nativeImage.createFromBuffer(bytes);
  const dimensions = decoded.getSize();
  if (
    decoded.isEmpty() ||
    dimensions.width < 1 ||
    dimensions.height < 1 ||
    dimensions.width > 4096 ||
    dimensions.height > 4096
  ) {
    throw new Error("图片无法解码或宽高超过 4096。");
  }
  return mime;
}

function extensionFromImageMime(mimeType: string | null): string {
  if (mimeType === "image/jpeg") return ".jpg";
  if (mimeType === "image/webp") return ".webp";
  return ".png";
}

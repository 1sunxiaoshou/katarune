import { z } from "zod";
import { AVATAR_CAMERA_VIEWS } from "./avatarCamera.ts";
import { actionKeySchema, packageExpressionFields, validateExpressions, packageText as text } from "./characterCapabilities.ts";
export { actionKeySchema };

export const DEFAULT_PACKAGE_ID = "builtin:default";
export const packageIdSchema = z.union([
  z.literal(DEFAULT_PACKAGE_ID),
  z.uuid(),
]);
export function isPackagePath(value: string): boolean {
  return (
    [...value].length <= 240 &&
    value
      .split("/")
      .every(
        (part) =>
          part.length > 0 &&
          part !== "." &&
          part !== ".." &&
          !/[\\:<>"|?*\u0000-\u001f\u007f]/.test(part) &&
          !/[ .]$/.test(part) &&
          !/^(con|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³])(?:\.|$)/i.test(part),
      )
  );
}
const path = z.string().refine(isPackagePath, "必须使用安全的包内相对路径。");
const playbackLayer = {
  layer: z.enum(["body", "upperBody", "head"]).optional(),
  blending: z.enum(["override", "additive"]).optional(),
  reference: path.optional(),
};
const oneShotPlaybackSchema = z.strictObject({ ...playbackLayer, kind: z.literal("oneShot"), motion: path, blendSeconds: z.number().min(0).max(2).optional() });
const loopPlaybackSchema = z.strictObject({ ...playbackLayer, kind: z.literal("loop"), enter: path.optional(), motion: path, exit: path.optional(), blendSeconds: z.number().min(0).max(2).optional() });
export const danceCameraKeySchema = z.strictObject({
  at: z.number().min(0).max(3600), view: z.enum(AVATAR_CAMERA_VIEWS),
});
export type DanceCameraKey = z.infer<typeof danceCameraKeySchema>;
const cameraSchema = z.discriminatedUnion("kind", [
  z.strictObject({
    kind: z.literal("track"), file: path,
    referenceHeight: z.number().positive().max(10).optional(),
    animation: text(200).optional(),
    shots: z.array(z.strictObject({ at: z.number().min(0).max(3600), node: text(200) })).min(1).max(256).superRefine((shots, context) => {
      shots.forEach((shot, index) => {
        if (index === 0 ? shot.at !== 0 : shot.at <= shots[index - 1]!.at)
          context.addIssue({ code: "custom", path: [index, "at"], message: "镜头段须从零开始并严格递增。" });
      });
    }).optional(),
  }),
  z.strictObject({ kind: z.literal("presets"), keys: z.array(danceCameraKeySchema).min(1).max(64).superRefine((keys, context) => {
    keys.forEach((key, index) => {
      if (index > 0 && key.at <= keys[index - 1]!.at)
        context.addIssue({ code: "custom", path: [index, "at"], message: "镜头时间必须严格递增。" });
    });
  }) }),
]);
export const performancePlaybackSchema = z.strictObject({
  kind: z.literal("performance"), motion: path, audio: path.optional(), subtitles: path.optional(),
  camera: cameraSchema.optional(),
  layer: z.literal("body").optional(), blending: z.literal("override").optional(),
  blendSeconds: z.number().min(0).max(2).optional(),
});
export type PerformancePlayback = z.infer<typeof performancePlaybackSchema>;
function validateActionBlending(value: z.infer<typeof oneShotPlaybackSchema> | z.infer<typeof loopPlaybackSchema>, context: z.RefinementCtx) {
  const blending = value.blending ?? (value.layer === "head" ? "additive" : "override");
  if ((value.layer ?? "body") === "body" && blending === "additive") context.addIssue({ code: "custom", path: ["blending"], message: "全身动作使用 override。" });
  if (value.reference && blending !== "additive") context.addIssue({ code: "custom", path: ["reference"], message: "reference 仅用于 additive。" });
}
export const actionPlaybackSchema = z.discriminatedUnion("kind", [oneShotPlaybackSchema, loopPlaybackSchema, performancePlaybackSchema]).superRefine((value, context) => {
  if (value.kind !== "performance") validateActionBlending(value, context);
});
export type ActionPlayback = z.infer<typeof actionPlaybackSchema>;
const actionKey = actionKeySchema;
const actionBindingsSchema = z.strictObject({
    greet: actionKey.optional(),
    nod: actionKey.optional(),
    shakeHead: actionKey.optional(),
    talk: actionKey.optional(),
    talkGesture: actionKey.optional(),
    think: actionKey.optional(),
    thinkGesture: actionKey.optional(),
    clap: actionKey.optional(),
    cheer: actionKey.optional(),
    encourage: actionKey.optional(),
    confused: actionKey.optional(),
    shrug: actionKey.optional(),
    point: actionKey.optional(),
    akimbo: actionKey.optional(),
    holdArms: actionKey.optional(),
    afraid: actionKey.optional(),
    downcast: actionKey.optional(),
    alert: actionKey.optional(),
    read: actionKey.optional(),
    whisper: actionKey.optional(),
});
export const ACTION_BINDING_KEYS = actionBindingsSchema.keyof().options;
const actionBindingLabels: Record<(typeof ACTION_BINDING_KEYS)[number], string> = {
  greet: "问候", nod: "点头", shakeHead: "摇头", talk: "交谈", talkGesture: "说话手势",
  think: "思考", thinkGesture: "思考手势", clap: "鼓掌", cheer: "欢呼", encourage: "鼓励",
  confused: "疑惑", shrug: "耸肩", point: "向前指", akimbo: "叉腰", holdArms: "抱臂",
  afraid: "害怕", downcast: "低落", alert: "警觉", read: "阅读", whisper: "低语",
};
export function actionBindingLabel(semantic: string): string | undefined {
  const key = ACTION_BINDING_KEYS.find(key => key === semantic);
  return key === undefined ? undefined : actionBindingLabels[key];
}
const manifestFields = {
  name: text(80),
  version: z.string().regex(/^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$/),
  author: text(200).optional(),
  license: text(2000, true).optional(),
  persona: z
    .string()
    .refine(
      (value) =>
        [...value].length <= 20_000 &&
        !/[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/.test(value),
      "人格设定过长或包含不支持的控制字符。",
    )
    .optional(),
  portrait: path.optional(),
  thumbnail: path.optional(),
  model: path,
};
export const packageActionSchema = z.strictObject({
  key: actionKey, name: text(80), description: text(1000, true), playback: actionPlaybackSchema,
});
export type PackageAction = z.infer<typeof packageActionSchema>;
const unitWeight = z.number().min(0).max(1);
const strideSchema = z.strictObject({
  cycleMeters: z.number().min(0.1).max(8),
});
const gaitSchema = z.strictObject({
  action: actionKey,
  metersPerSecond: z.number().min(0.1).max(8),
  stride: strideSchema.optional(),
});
const groundingSchema = z.strictObject({
  ankleHeight: z.number().min(0.01).max(0.35),
  maxPelvisOffset: z.number().min(0.01).max(0.25),
  poses: z.array(z.strictObject({ action: actionKey, left: unitWeight, right: unitWeight })).max(256).optional(),
});
export const bodyTypeSchema = z.enum(["girl", "loli", "lady"]);
export type BodyType = z.infer<typeof bodyTypeSchema>;
export const bodyProfileSchema = z.strictObject({
    standingRootY: z.number().min(-2).max(2),
    height: z.number().min(0.4).max(2.5),
    radius: z.number().min(0.08).max(0.5),
    walk: gaitSchema.extend({ metersPerSecond: z.number().min(0.1).max(3) }).optional(),
    gaits: z.array(gaitSchema).max(16).optional(),
    grounding: groundingSchema.optional(),
});
export function validateBodyProfile(
  body: z.infer<typeof bodyProfileSchema>,
  actions: ReadonlyMap<string, PackageAction>,
  base: string | undefined,
  allowInherited: boolean,
  context: z.RefinementCtx,
) {
  if (body.radius * 2 >= body.height)
    context.addIssue({ code: "custom", path: ["body", "radius"], message: "碰撞体直径必须小于高度。" });
  const { walk, gaits, grounding } = body;
  const configured = new Set<string>();
  const checkBody = (key: string, path: (string | number)[], moving: boolean) => {
    const clip = actions.get(key)?.playback;
    // Type-owned gait/stance references are checked again against the resolved actions in main.
    if (!clip && allowInherited && !configured.has(key)) {
      configured.add(key);
      return;
    }
    if (configured.has(key) || key === base || !clip || clip.kind === "performance" ||
        (clip.layer ?? "body") !== "body" || clip.blending === "additive" ||
        (moving && (clip.kind !== "loop" || clip.enter || clip.exit)))
      context.addIssue({ code: "custom", path: ["body", ...path, "action"], message: moving
        ? "每种步态须引用独立的全身循环动作，不含进退段。"
        : "站姿须引用独立的全身普通动作。" });
    configured.add(key);
  };
  if (walk) checkBody(walk.action, ["walk"], true);
  gaits?.forEach((gait, i) => checkBody(gait.action, ["gaits", i], true));
  grounding?.poses?.forEach((pose, i) => checkBody(pose.action, ["grounding", "poses", i], false));
}

const phase = z.number().min(0).lt(1);
const leftJump = z.array(z.strictObject({ first: phase, end: z.number().positive().max(1) }))
  .max(64).refine(windows => windows.every(({ first, end }, i) =>
    first < end && first >= (windows[i - 1]?.end ?? 0)), "起跳区间必须有序且不重叠。");
const originalMotionSchema = z.strictObject({
  air: z.strictObject({
    jumpBufferSeconds: z.number().positive().max(1),
    stopAnimatorMoveTime: z.strictObject({
      jump: z.number().positive().max(1), walk: z.number().positive().max(1),
      run: z.number().positive().max(1), sprint: z.number().positive().max(1),
    }),
    leftJump: z.strictObject({ walk: leftJump, run: leftJump }),
    walkAfter: phase, runAfter: phase,
    landingPhase: z.strictObject({ run: phase, sprint: phase }),
  }),
  events: z.array(z.strictObject({
    clip: z.enum(["land-low", "land-high", "roll"]),
    frames: z.int().min(1).max(2000),
    transition: z.int().positive(),
    release: z.int().nonnegative().optional(),
  }).refine(event => event.transition <= event.frames && (event.clip === "land-high"
    ? event.release !== undefined && event.release < event.transition : event.release === undefined)))
    .length(3).refine(events => new Set(events.map(event => event.clip)).size === 3),
});

const optionKey = z.string().regex(/^[a-z][A-Za-z0-9_-]{0,47}$/);
const optionFields = { key: optionKey, name: text(80) };
const toggleOption = z.strictObject({ ...optionFields, type: z.literal("boolean"), default: z.boolean() });
const choiceOption = z.strictObject({
  ...optionFields, type: z.literal("enum"), default: optionKey,
  choices: z.array(z.strictObject({ value: optionKey, name: text(80) })).min(2).max(32),
});
export const packageOptionsSchema = z.array(z.discriminatedUnion("type", [toggleOption, choiceOption]))
  .max(32).superRefine((options, ctx) => {
    const keys = new Set<string>();
    for (const [i, option] of options.entries()) {
      if (keys.has(option.key)) ctx.addIssue({ code: "custom", path: [i, "key"], message: "形象选项标识重复。" });
      keys.add(option.key);
      if (option.type !== "enum") continue;
      const choices = new Set(option.choices.map(c => c.value));
      if (choices.size !== option.choices.length || !choices.has(option.default))
        ctx.addIssue({ code: "custom", path: [i, "choices"], message: "候选值须唯一并包含默认值。" });
    }
  });
export type PackageOption = z.infer<typeof packageOptionsSchema>[number];
export function acceptsOption(option: PackageOption, value: unknown): value is boolean | string {
  return option.type === "boolean" ? typeof value === "boolean" : option.choices.some(c => c.value === value);
}
export const selectedPackageOptionsSchema = z.array(z.discriminatedUnion("type", [
  toggleOption.extend({ value: z.boolean() }), choiceOption.extend({ value: optionKey }),
])).max(32);
export type SelectedPackageOptions = z.infer<typeof selectedPackageOptionsSchema>;

const fraction = z.number().positive().max(1);
const transitionSeconds = z.number().min(0).max(2);
const interactionTiming = z.strictObject({
  startBlend: transitionSeconds.positive(), returnAt: fraction, returnBlend: transitionSeconds,
  loopAt: fraction.optional(), loopBlend: transitionSeconds.optional(), loopOffset: z.number().min(0).lt(1).optional(),
  exitBlend: transitionSeconds.optional(), exitOffset: z.number().min(0).lt(1).optional(),
}).refine(t => {
  const fields = [t.loopAt, t.loopBlend, t.loopOffset, t.exitBlend, t.exitOffset];
  return fields.every(v => v === undefined) || (fields.every(v => v !== undefined) && t.exitOffset! < t.returnAt);
}, "循环过渡须同时声明入场、循环与退出参数");

export const characterPackageManifestSchema = z.strictObject({
  ...manifestFields,
  formatVersion: z.literal(4),
  native: z.strictObject({
    packageId: z.uuid(),
    platform: z.literal("StandaloneWindows64"),
    modelSha256: z.string().regex(/^[a-f0-9]{64}$/),
    standingRootY: z.number().min(0).max(.12).optional(),
    motion: originalMotionSchema.optional(),
    interactiveActions: z.array(actionKey).max(64).optional(),
    interactionTimings: z.record(actionKey, interactionTiming).refine(v => Object.keys(v).length <= 64).optional(),
  }).optional(),
  bodyType: bodyTypeSchema.optional(),
  body: bodyProfileSchema.optional(),
  entrance: actionKey.optional(),
  options: packageOptionsSchema.optional(),
  actions: z.array(packageActionSchema).max(256),
  ...packageExpressionFields,
  idle: z.strictObject({ base: actionKey.optional(), variations: z.array(actionKey).max(32).optional() }).optional(),
  bindings: actionBindingsSchema.optional(),
}).superRefine((manifest, context) => {
  if (manifest.options?.length && !manifest.native)
    context.addIssue({ code: "custom", path: ["options"], message: "形象选项需要原生 Prefab 支持。" });
  if (manifest.native && (!manifest.bodyType || !manifest.model.endsWith(".prefab.bundle")))
    context.addIssue({ code: "custom", path: ["native"], message: "原生角色需要体型和 Prefab 模型。" });
  const actions = new Map<string, typeof manifest.actions[number]>();
  manifest.actions.forEach((action, index) => {
    if (actions.has(action.key)) context.addIssue({ code: "custom", path: ["actions", index, "key"], message: "包内动作标识必须唯一。" });
    actions.set(action.key, action);
  });
  validateExpressions(manifest.expressions, manifest.aiExpressions, context);
  const check = (key: string, path: (string | number)[], kind?: "oneShot" | "loop") => {
    const action = actions.get(key);
    if (!action) context.addIssue({ code: "custom", path, message: "引用的动作不存在。" });
    else if (kind ? action.playback.kind !== kind : action.playback.kind === "performance")
      context.addIssue({ code: "custom", path, message: kind === "loop" ? "基础待机必须引用循环动作。" : kind === "oneShot" ? "待机变化必须引用单次动作。" : "固定用途必须引用普通动作。" });
    if (kind && action && ((action.playback.layer ?? "body") !== "body" || (action.playback.blending ?? "override") !== "override" || (action.playback.kind === "loop" && (action.playback.enter || action.playback.exit))))
      context.addIssue({ code: "custom", path, message: "自动待机使用全身覆盖，基础循环不包含进入或退出段。" });
  };
  if (manifest.body) validateBodyProfile(manifest.body, actions, manifest.idle?.base,
    !!manifest.bodyType, context);
  if (manifest.idle?.base && (!manifest.bodyType || actions.has(manifest.idle.base))) check(manifest.idle.base, ["idle", "base"], "loop");
  if (manifest.entrance) {
    check(manifest.entrance, ["entrance"], "oneShot");
    if (manifest.idle?.variations?.includes(manifest.entrance))
      context.addIssue({ code: "custom", path: ["entrance"], message: "入场动作不能同时作为待机变化。" });
  }
  const variations = manifest.idle?.variations ?? [];
  if (new Set(variations).size !== variations.length) context.addIssue({ code: "custom", path: ["idle", "variations"], message: "待机变化不能重复引用。" });
  variations.forEach((key, i) => check(key, ["idle", "variations", i], "oneShot"));
  for (const [role, key] of Object.entries(manifest.bindings ?? {})) if (key !== undefined) check(key, ["bindings", role]);
});
export type CharacterPackageManifest = z.infer<
  typeof characterPackageManifestSchema
>;
export const actionPackManifestSchema = z.strictObject({
  formatVersion: z.literal(3),
  kind: z.literal("actions"),
  name: text(80),
  version: z.string().regex(/^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$/),
  author: text(200).optional(),
  license: text(2000, true).optional(),
  actions: z.array(packageActionSchema).min(1).max(256),
}).superRefine((manifest, context) => {
  const keys = new Set<string>();
  manifest.actions.forEach((action, index) => {
    if (keys.has(action.key)) {
      context.addIssue({ code: "custom", path: ["actions", index, "key"], message: "包内动作标识必须唯一。" });
    }
    keys.add(action.key);
  });
});
export type ActionPackManifest = z.infer<typeof actionPackManifestSchema>;
export const characterPackageSchema = z.strictObject({
  id: packageIdSchema,
  builtin: z.boolean(),
  manifest: characterPackageManifestSchema,
  portraitAssetId: z.uuid().nullable(),
  thumbnailAssetId: z.uuid().nullable(),
  actions: z.array(
    z.strictObject({
      id: z.uuid(),
      name: z.string(),
      description: z.string(),
      key: actionKey,
      playback: actionPlaybackSchema,
    }),
  ),
  referenceCount: z.number().int().nonnegative(),
});
export type CharacterPackage = z.infer<typeof characterPackageSchema>;
export const packageListSchema = z.array(characterPackageSchema);
export const packageIdRequestSchema = z.strictObject({ id: packageIdSchema });
export const packageBindSchema = z.strictObject({
  characterId: z.uuid(),
  packageId: packageIdSchema,
});
export type PackageBindRequest = z.infer<typeof packageBindSchema>;
export const setPackageOptionSchema = packageBindSchema.extend({
  key: optionKey, value: z.union([z.boolean(), optionKey, z.null()]),
});
export type SetPackageOptionRequest = z.infer<typeof setPackageOptionSchema>;
export const packageImportRequestSchema = z.strictObject({
  requestId: z.uuid(),
});
export const packageImportResultSchema = z.strictObject({
  canceled: z.boolean(),
  package: characterPackageSchema.nullable(),
});
export const packageProgressSchema = z.strictObject({
  requestId: z.uuid(),
  phase: z.enum(["reading", "extracting", "checking", "converting", "publishing", "activating"]),
  files: z.number().int().nonnegative(),
});
export type PackageProgress = z.infer<typeof packageProgressSchema>;
export const PACKAGE_CHANNELS = {
  list: "character-packages:list",
  detail: "character-packages:detail",
  import: "character-packages:import",
  cancel: "character-packages:cancel",
  remove: "character-packages:delete",
  bind: "character-packages:bind",
  options: "character-packages:options",
  setOption: "character-packages:set-option",
  progress: "character-packages:progress",
} as const;

// Main -> Unity only. Paths are never passed to renderer.
// Derived from verified assets by main, never from the authored manifest.
export type RuntimeBundleHashes = Partial<Record<
  `${"motion" | "enter" | "exit" | "reference"}Sha256`, string
>>;

export interface RuntimeCharacterPackage {
  descriptorVersion: 1;
  expressions: CharacterPackageManifest["expressions"];
  grants: { actions: string[]; expressions: string[] };
  id: string;
  version: string;
  model: string;
  prefab?: boolean;
  bodyType?: BodyType;
  originalMotionJson?: string;
  options?: { key: string; value: string }[];
  entrance?: string;
  programActionIds?: string[];
  body?: CharacterPackageManifest["body"];
  idle: { base?: string; variations: string[] };
  actions: Array<CharacterPackage["actions"][number] & { playback: ActionPlayback & RuntimeBundleHashes & { interaction?: z.infer<typeof interactionTiming> } }>;
  bindings: { role: string; actionId: string }[];
}

export function playbackFiles(playback: ActionPlayback): string[] {
  return [playback.motion, ...(playback.kind === "loop" ? [playback.enter, playback.exit] : []), ...(playback.kind !== "performance" ? [playback.reference] : [])].filter((file): file is string => file !== undefined);
}
export function primaryPlaybackFile(playback: ActionPlayback): string { return playback.motion; }
export function packageAnimationFiles(manifest: { actions: readonly { playback: ActionPlayback }[] }): string[] {
  return [...new Set(manifest.actions.flatMap(action => playbackFiles(action.playback)))];
}
export function packageAudioFiles(manifest: { actions: readonly { playback: ActionPlayback }[] }): string[] {
  return [...new Set(manifest.actions.flatMap(action => action.playback.kind === "performance" && action.playback.audio ? [action.playback.audio] : []))];
}
export function packageSubtitleFiles(manifest: { actions: readonly { playback: ActionPlayback }[] }): string[] {
  return [...new Set(manifest.actions.flatMap(action => action.playback.kind === "performance" && action.playback.subtitles ? [action.playback.subtitles] : []))];
}
export function packageCameraFiles(manifest: { actions: readonly { playback: ActionPlayback }[] }): string[] {
  return [...new Set(manifest.actions.flatMap(action => action.playback.kind === "performance" && action.playback.camera?.kind === "track" ? [action.playback.camera.file] : []))];
}

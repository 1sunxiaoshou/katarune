import { avatarPresentationSchema, avatarWindowReportSchema } from "./avatarDesktop";
import * as z from "zod/mini";
import { avatarPerformanceStateSchema } from "./avatarPerformance";
import { safeErrorSchema } from "./diagnostics";

export const avatarBindingSchema = z.object({
  characterId: z.uuid(),
  threadId: z.string().check(z.minLength(1)),
});
export type AvatarBinding = z.infer<typeof avatarBindingSchema>;
export const avatarTextInputSchema = z.object({
  id: z.uuid(),
  binding: avatarBindingSchema,
  text: z.string().check(z.minLength(1), z.maxLength(20_000)),
});
export const avatarTextResultSchema = z.object({
  id: z.uuid(),
  error: z.nullable(z.string().check(z.maxLength(1000))),
});
export type AvatarTextInput = z.infer<typeof avatarTextInputSchema>;
export const avatarPlaySchema = z.object({ action: z.string().check(z.minLength(1), z.maxLength(256)) });
export const avatarDanceAcceptedSchema = z.object({
  status: z.literal("accepted"), performanceId: z.uuid(), action: z.string().check(z.minLength(1), z.maxLength(256)),
});
const danceState = z.enum(["accepted", "preparing", "started", "completed", "cancelled", "failed"]);
export const avatarDanceStateSchema = z.object({
  performanceId: z.uuid(), toolCallId: z.string().check(z.minLength(1), z.maxLength(256)),
  actionId: z.string().check(z.minLength(1), z.maxLength(256)), action: z.string().check(z.minLength(1), z.maxLength(256)),
  state: danceState, error: z.optional(z.string().check(z.maxLength(4000))),
});
export type AvatarDanceState = z.infer<typeof avatarDanceStateSchema>;
export const avatarStatusSchema = z.object({
  live: z.optional(z.boolean()),
  dance: z.optional(avatarDanceStateSchema),
  performances: z.optional(z.array(avatarPerformanceStateSchema).check(z.maxLength(64))),
  busy: z.optional(z.boolean()),
  phase: z.enum(["stopped", "starting", "switching", "ready", "error"]),
  binding: z.nullable(avatarBindingSchema),
  pendingBinding: z.optional(avatarBindingSchema),
  failedBinding: z.optional(avatarBindingSchema),
  error: z.nullable(z.string()),
  voice: z.optional(z.object({
    desired: z.boolean(),
    phase: z.enum(["idle", "preparing", "listening", "recording", "transcribing", "waiting", "error"]),
    error: z.nullable(z.string()),
  })),
  playback: z.optional(z.object({ runId: z.string(), state: z.enum(["playing", "paused", "completed", "interrupted"]) })),
});
export type AvatarStatus = z.infer<typeof avatarStatusSchema>;
export const avatarSpeechErrorSchema = z.string().check(z.minLength(1), z.maxLength(4000));
export const avatarVoiceStateSchema = z.object({
  binding: avatarBindingSchema,
  phase: z.enum(["idle", "preparing", "listening", "recording", "transcribing", "waiting", "error"]),
  error: z.nullable(z.string()),
  level: z.optional(z.number().check(z.gte(0), z.lte(1))),
});
export const avatarPlaybackControlSchema = z.object({
  binding: avatarBindingSchema,
  action: z.enum(["pause", "resume", "interrupt"]),
});
export const avatarUserSubtitleSchema = z.object({ binding: avatarBindingSchema, text: z.string().check(z.minLength(1), z.maxLength(20_000)) });
export type AvatarUserSubtitleRequest = z.infer<typeof avatarUserSubtitleSchema>;
export type AvatarVoiceStateRequest = z.infer<typeof avatarVoiceStateSchema>;
export type AvatarPlaybackControlRequest = z.infer<typeof avatarPlaybackControlSchema>;

const identifier = z.string().check(z.minLength(1), z.maxLength(256));
// JsonUtility writes an unset string as "". Normalize only optional identifiers;
// action IDs, labels and other required identifiers must still be nonempty.
const optionalIdentifier = z.optional(z.pipe(
  z.nullable(z.union([identifier, z.literal("")])),
  z.transform((value: string | null) => value === "" ? null : value),
));
export const avatarCapabilitiesSchema = z.object({
  actions: z
    .array(
      z.object({
        id: identifier,
        label: identifier,
        description: z.optional(z.string().check(z.maxLength(2000))),
        kind: z.optional(z.enum(["oneShot", "loop", "performance"])),
        idle: z.optional(z.boolean()),
        layer: z.optional(z.enum(["body", "upperBody", "head"])),
        key: optionalIdentifier,
        semantic: optionalIdentifier,
        durationSeconds: z.optional(
          z.number().check(z.gte(0), z.lte(3_600)),
        ),
      }),
    )
    .check(z.maxLength(288)),
  expressions: z.array(identifier).check(z.maxLength(129)),
  expressionOptions: z.optional(z.array(z.object({
    key: identifier, name: identifier, description: z.string().check(z.maxLength(2000)),
  })).check(z.maxLength(128))),
}).check(z.superRefine((caps, ctx) => {
  const keys = caps.expressionOptions?.map(item => item.key) ?? [];
  if (new Set(keys).size !== keys.length || keys.some(key => !caps.expressions.includes(key) || key === "neutral"))
    ctx.addIssue({ code: "custom", message: "人物表情声明不匹配。" });
}));
export type AvatarCapabilities = z.infer<typeof avatarCapabilitiesSchema>;
export const AVATAR_PROTOCOL = 1;
export const avatarReplySchema = z.discriminatedUnion("type", [
  z.object({ type: z.literal("hello"), protocol: z.number(), connectionId: z.uuid() }),
  z.object({ type: z.literal("diagnostic"), processInstanceId: z.uuid(), sequence: z.number().check(z.int(), z.gte(0)),
    timestamp: z.string().check(z.maxLength(40)), dropped: z.number().check(z.int(), z.gte(0)), error: safeErrorSchema }),
  z.object({ type: z.literal("dance"), id: z.uuid(), actionId: identifier,
    status: danceState, error: z.optional(z.nullable(z.string().check(z.maxLength(4000)))) }),
  z.object({ type: z.literal("performance"), performance: avatarPerformanceStateSchema }),
  avatarPresentationSchema, avatarWindowReportSchema,
  z.object({ type: z.literal("startup-error"), error: z.string().check(z.minLength(1), z.maxLength(4000)) }),
  z.object({ type: z.literal("playback"), runId: z.string(), active: z.boolean(),
    state: z.enum(["playing", "paused", "completed", "interrupted"]) }),
  z.object({
    type: z.literal("speech"),
    id: z.uuid(),
    runId: z.optional(z.nullable(z.string())),
    status: z.enum(["started", "completed", "cancelled", "failed"]),
    error: z.optional(z.nullable(z.string())),
  }),
  z.object({ type: z.literal("dialogue-completed"), runId: z.uuid(), dialogueId: z.string() }),
  z.object({ type: z.literal("dialogue-delivery"), runId: z.uuid(), dialogueId: identifier,
    delivery: z.enum(["spoken", "chat-only"]) }),
  z.object({
    type: z.literal("action"),
    id: z.uuid(),
    instanceId: optionalIdentifier,
    loop: z.optional(z.boolean()),
    status: z.enum(["started", "completed", "cancelled", "failed"]),
    error: z.optional(z.string()),
  }),
  z.object({
    type: z.literal("expression"),
    id: z.uuid(),
    status: z.enum(["applied", "failed"]),
    error: z.optional(z.string()),
  }),
  z.object({
    type: z.literal("ready"),
    instanceId: z.uuid(),
    capabilities: avatarCapabilitiesSchema,
  }),
  z.object({
    type: z.literal("selection"),
    id: z.uuid(),
    selectionId: z.union([z.uuid(), z.literal("")]),
    instanceId: z.uuid(),
    packageId: identifier,
    version: identifier,
    state: z.enum(["prepared", "committed"]),
    capabilities: avatarCapabilitiesSchema,
  }),
  z.object({
    type: z.literal("result"),
    id: z.uuid(),
    ok: z.boolean(),
    error: z.optional(z.string()),
  }),
]);
export type AvatarReply = z.infer<typeof avatarReplySchema>;
export const AVATAR_CHANNELS = {
  start: "avatar:start",
  stop: "avatar:stop",
  status: "avatar:status",
  getVideo: "avatar:video:get",
  setVideo: "avatar:video:set",
  changed: "avatar:changed",
  speechError: "avatar:speech-error",
  voiceState: "avatar:voice-state",
  playbackControl: "avatar:playback-control",
  userSubtitle: "avatar:user-subtitle",
  openChat: "avatar:open-chat",
  textInput: "avatar:text-input",
  textResult: "avatar:text-result",
} as const;

import { z } from "zod";

export const packageText = (max: number, multiline = false) =>
  z
    .string()
    .refine(
      (value) =>
        value.trim().length > 0 &&
        [...value].length <= max &&
        !(
          multiline
            ? /[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/
            : /[\u0000-\u001f\u007f]/
        ).test(value),
      "文本为空、过长或包含控制字符。",
    );

export const actionKeySchema = z.string().regex(/^[a-z0-9]+(?:-[a-z0-9]+)*$/).max(80);
const actionKey = actionKeySchema;

// Presence of this section opts into an allowlist. Omitted actions stay available
// for manual playback and locomotion, including when the list is empty.
export const characterCapabilitiesSchema = z.strictObject({
  actions: z.array(actionKey).max(256),
  expressions: z.array(z.strictObject({
    key: actionKey.refine(key => key !== "neutral", "neutral 保留用于复位。"),
    name: packageText(80),
    description: packageText(1000, true),
    source: packageText(256),
    allowAi: z.boolean().default(false),
  })).max(128),
}).superRefine(({ actions, expressions }, ctx) => {
  if (new Set(actions).size !== actions.length)
    ctx.addIssue({ code: "custom", path: ["actions"], message: "重复授权动作。" });
  if (new Set(expressions.map(e => e.key)).size !== expressions.length)
    ctx.addIssue({ code: "custom", path: ["expressions"], message: "表情标识必须唯一。" });
});

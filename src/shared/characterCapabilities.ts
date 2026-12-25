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

const expression = z.strictObject({
  key: actionKeySchema.refine(key => key !== "neutral", "neutral 保留用于复位。"),
  name: packageText(80),
  description: packageText(1000, true),
  source: packageText(256),
});
const keys = (limit: number) => z.array(actionKeySchema).max(limit)
  .refine(list => new Set(list).size === list.length, "白名单标识不能重复。")
  .default([]);

export const characterDeclarationFields = {
  expressions: z.array(expression).max(128)
    .refine(items => new Set(items.map(e => e.key)).size === items.length, "表情标识必须唯一。")
    .default([]),
  aiWhitelist: z.strictObject({ actions: keys(256), expressions: keys(128) })
    .prefault({}),
};

export const packageExpressionFields = {
  expressions: characterDeclarationFields.expressions,
  aiExpressions: keys(128),
};

export function validateExpressions(
  expressions: { key: string }[], grants: string[], context: z.RefinementCtx, path: string[] = ["aiExpressions"],
) {
  const expressionKeys = new Set(expressions.map(e => e.key));
  grants.forEach((key, index) => {
    if (!expressionKeys.has(key)) context.addIssue({ code: "custom", path: [...path, index],
      message: `未定义表情 ${key}。` });
  });
}

const declaration = z.object(characterDeclarationFields);
export function validateWhitelist(
  { expressions, aiWhitelist }: z.infer<typeof declaration>,
  eligibleActions: ReadonlySet<string>,
  context: z.RefinementCtx,
) {
  aiWhitelist.actions.forEach((key, index) => {
    if (!eligibleActions.has(key)) context.addIssue({ code: "custom", path: ["aiWhitelist", "actions", index],
      message: `只能授权已定义的非待机动作或演出，无法授权 ${key}。` });
  });
  validateExpressions(expressions, aiWhitelist.expressions, context, ["aiWhitelist", "expressions"]);
}

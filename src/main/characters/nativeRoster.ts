import { z } from "zod";
import { actionKeySchema, characterDeclarationFields, packageText } from "../../shared/characterCapabilities.ts";

const action = z.strictObject({
  key: actionKeySchema,
  clip: z.string().regex(/^[A-Za-z0-9_+-]+$/),
  name: packageText(80),
  description: packageText(1000, true),
  role: z.enum(["entrance", "variation"]).optional(),
});

const entry = z.strictObject({
  id: z.string().regex(/^[a-z][a-z0-9-]{0,39}$/)
    .refine(id => !["default", "desktop", "girl", "lady", "loli"].includes(id)),
  name: z.string().trim().min(1).max(80),
  model: z.string().regex(/^Avatar_(Girl|Lady|Loli)_[A-Za-z0-9_]+$/),
  packageId: z.uuid(),
  actions: z.array(action).max(256).default([])
    .refine(list => new Set(list.map(a => a.key)).size === list.length && list.filter(a => a.role === "entrance").length <= 1,
      "动作标识不能重复，入场动作至多一个。"),
  ...characterDeclarationFields,
  openEyeSockets: z.boolean().optional(),
  skinOnFourthBand: z.boolean().optional(),
  floating: z.boolean().optional(),
}).transform(item => ({
  ...item,
  bodyType: z.enum(["girl", "lady", "loli"]).parse(item.model.split("_")[1]?.toLowerCase()),
}));

export const nativeRosterSchema = z.array(entry).min(1)
  .refine(rows => new Set(rows.map(row => row.packageId)).size === rows.length, "角色包 ID 不能重复")
  .refine(rows => new Set(rows.map(row => row.id)).size === rows.length, "重复的开发角色 ID");

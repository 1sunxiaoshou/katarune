import { z } from "zod";
import roster from "./nativeRoster.json" with { type: "json" };

// This list is bundled with the developer tools. A package cannot add to it.
const entry = z.strictObject({
  id: z.string().regex(/^[a-z][a-z0-9-]{0,39}$/)
    .refine(id => !["default", "desktop", "girl", "lady", "loli"].includes(id)),
  name: z.string().trim().min(1).max(80),
  model: z.string().regex(/^Avatar_(Girl|Lady|Loli)_[A-Za-z0-9_]+$/),
  props: z.array(z.string().regex(/^[A-Za-z0-9_]+$/)).default([]),
  floating: z.boolean().optional(),
}).transform(item => ({
  ...item,
  bodyType: z.enum(["girl", "lady", "loli"]).parse(item.model.split("_")[1]?.toLowerCase()),
}));

export const nativeRoster = z.array(entry).min(1)
  .refine(rows => new Set(rows.map(row => row.id)).size === rows.length, "重复的开发角色 ID")
  .parse(roster);
export const nativeIds = nativeRoster.map(row => row.id);
export function nativeEntry(id: string) {
  const row = nativeRoster.find(item => item.id === id);
  if (!row) throw new Error("开发角色未登记。");
  return row;
}

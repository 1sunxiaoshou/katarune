import * as z from "zod/mini";

export const avatarVideoSchema = z.strictObject({
  hdr: z.boolean(),
  bloom: z.boolean(),
  threshold: z.number().check(z.gte(0), z.lte(4)),
  strength: z.number().check(z.gte(0), z.lte(1)),
  radius: z.number().check(z.gte(0.25), z.lte(4)),
  compression: z.boolean(),
  knee: z.number().check(z.gte(0.25), z.lte(0.99)),
});
export type AvatarVideo = z.infer<typeof avatarVideoSchema>;
export const defaultAvatarVideo: AvatarVideo = {
  hdr: true, bloom: true, threshold: 1, strength: 0.12, radius: 1,
  compression: true, knee: 0.76,
};

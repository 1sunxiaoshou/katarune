import * as z from "zod/mini";

export const avatarVideoSchema = z.strictObject({ postProcessing: z.boolean() });
export type AvatarVideo = z.infer<typeof avatarVideoSchema>;
export const defaultAvatarVideo: AvatarVideo = { postProcessing: true };

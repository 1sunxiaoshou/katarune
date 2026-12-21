import { rename, rm, writeFile } from "node:fs/promises";
import { setTimeout as delay } from "node:timers/promises";
import * as z from "zod/mini";
import { avatarVideoSchema, defaultAvatarVideo, type AvatarVideo } from "../../shared/avatarVideo";

// Only the saved desktop file may contain the old controls. IPC accepts the switch alone.
const previousVideo = z.object({ hdr: z.boolean(), bloom: z.boolean(), compression: z.boolean() });

export function readVideoPreference(value: unknown): AvatarVideo {
  const current = avatarVideoSchema.safeParse(value);
  if (current.success) return current.data;
  const previous = previousVideo.safeParse(value);
  if (!previous.success) return defaultAvatarVideo;
  const { hdr, bloom, compression } = previous.data;
  return { postProcessing: hdr && (bloom || compression) };
}

/** Replace only after a complete write; Windows readers may briefly lock rename. */
export async function writeDesktopPreferences(file: string, contents: string): Promise<void> {
  const staging = `${file}.tmp`;
  try {
    await writeFile(staging, contents, "utf8");
    for (let attempt = 0; ; attempt++) {
      try { await rename(staging, file); return; }
      catch (error) {
        const retryable = error && typeof error === "object" && "code" in error
          && ["EPERM", "EACCES", "EBUSY"].includes(String(error.code));
        if (!retryable || attempt >= 5) throw error;
        await delay(25 * 2 ** attempt);
      }
    }
  } finally {
    await rm(staging, { force: true }).catch(() => {});
  }
}

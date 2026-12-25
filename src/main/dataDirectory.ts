import { mkdirSync } from "node:fs";
import { join } from "node:path";

// A new storage generation has its own root. Keep it in sync with the NSIS
// cleanup identity. Updates within this generation use Drizzle migrations.
export function prepareDataDirectory(appData: string, packaged: boolean): string {
  const directory = join(appData, packaged ? "katarune-runtime-v1" : "katarune-runtime-v1-development");
  mkdirSync(directory, { recursive: true });
  return directory;
}

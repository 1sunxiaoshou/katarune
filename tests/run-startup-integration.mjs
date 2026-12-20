import { spawn } from "node:child_process";
import { readFile } from "node:fs/promises";
import { parseActionPackManifest } from "../src/main/characters/packageArchive.ts";
import { writeArchive } from "../scripts/build-character-packs.mjs";
import { mkdirSync, mkdtempSync } from "node:fs";
import { resolve, join } from "node:path";
import electronPath from "electron";

const root = resolve(import.meta.dirname, "..");
const output = join(root, ".test-dist", "startup-runs");
mkdirSync(output, { recursive: true });
const directory = mkdtempSync(join(output, "run-"));
mkdirSync(join(directory, "session-data"));
const { ELECTRON_RENDERER_URL: _devUrl, ...environment } = process.env;
const development = process.argv.includes("--dev");
if (!process.argv.includes("--backgrounds")) {
  for (const key of ["interaction", "dance"]) {
    const folder = join(root, "resources/shared-actions", key);
    const pack = parseActionPackManifest(await readFile(join(folder, "manifest.json"), "utf8"));
    await writeArchive(pack, file => join(folder, file), join(directory, key + ".zip"));
  }
}
const entry = join(root, "tests", "startup.integration.mjs");
const child = spawn(
  development ? process.execPath : electronPath,
  development ? [join(root, "node_modules/electron-vite/bin/electron-vite.js"), "--entry", entry]
    : [entry],
  {
    cwd: root,
    windowsHide: true,
    stdio: "inherit",
    env: { ...environment, KATARUNE_STARTUP_TEST_DIR: directory, KATARUNE_STARTUP_TEST_SCENARIO: process.argv.includes("--backgrounds") ? "backgrounds" : process.argv.includes("--actions") ? "actions" : "all" },
  },
);
child.once("error", (error) => {
  console.error(error);
  process.exitCode = 1;
});
child.once("exit", (code) => {
  process.exitCode = code ?? 1;
});

import { spawn } from "node:child_process";
import { cp, mkdir, mkdtemp, readFile, realpath, rename, rm, stat } from "node:fs/promises";
import { tmpdir } from "node:os";
import { basename, join, resolve } from "node:path";
import { readReleasePackage } from "./verify-windows-release.mjs";

const root = resolve(import.meta.dirname, "..");
if (process.platform !== "win32") throw new Error("build:avatar requires Windows.");
const { version: appVersion } = readReleasePackage();
const project = join(root, "unity", "KataruneAvatar");
const versionFile = await readFile(join(project, "ProjectSettings", "ProjectVersion.txt"), "utf8");
const version = versionFile.match(/^m_EditorVersion: (.+)$/m)?.[1].trim();
if (!version) throw new Error("Cannot read the project's Unity Editor version.");
const development = process.argv.includes("--development");
const output = development ? join(project, "Builds") : join(root, "build", "release");
const destination = join(output, development ? "Windows-v1" : "avatar");
await mkdir(output, { recursive: true });
const staging = await mkdtemp(join(output, "avatar-"));

// Unity includes every Resources directory, even ones under ignored local
// authoring folders. Build the distribution from an isolated project.
async function releaseProject(workspace) {
  const target = join(workspace, "unity", "KataruneAvatar");
  for (const name of ["Assets", "Packages", "ProjectSettings"]) {
    await cp(join(project, name), join(target, name), {
      recursive: true,
      filter: path => !["KataruneLocal", "KataruneLocal.meta", "Temp", "Temp.meta"].includes(basename(path)),
    });
  }
  // Seed only package sources. Unity resolves the lock file and compiles the
  // application from scratch, without re-cloning large Git dependencies.
  const cache = join(project, "Library", "PackageCache");
  if ((await stat(cache).catch(() => null))?.isDirectory())
    await cp(cache, join(target, "Library", "PackageCache"), { recursive: true });
  const model = "resources/characters/default-package/avatar/model.vrm";
  for (const name of ["package.json", model]) await cp(join(root, name), join(workspace, name));
  return target;
}

let workspace;
try {
  // Unity resolves script paths using long names. Windows TEMP may be an 8.3 alias.
  if (!development) workspace = await mkdtemp(join(await realpath(tmpdir()), "kr-player-"));
  const source = workspace ? await releaseProject(workspace) : project;
  await new Promise((accept, reject) => {
    const child = spawn("unity", ["run", source, "--editor-version", version, "--timeout", "1800", "--",
      "-executeMethod", "Katarune.Avatar.Editor.AvatarBuilder.BuildWindows"], {
      cwd: root,
      env: { ...process.env, KATARUNE_AVATAR_DISTRIBUTION: development ? "0" : "1", KATARUNE_AVATAR_BUILD_OUTPUT: join(staging, "KataruneAvatar.exe") },
      stdio: "inherit",
      windowsHide: true,
    });
    child.once("error", reject);
    child.once("exit", code => code === 0 ? accept() : reject(new Error(`Unity build failed (${code}).`)));
  });
  const playerVersion = (await readFile(join(staging, "app-version.txt"), "utf8")).trim();
  if (playerVersion !== appVersion) throw new Error("Unity Player version differs from package.json.");
  // Publish only complete, version-matched builds. Keep the previous build
  // in place if Unity fails or an in-use destination cannot be replaced.
  const backup = staging + "-previous";
  let replaced = false;
  try {
    await rename(destination, backup);
    replaced = true;
  } catch (error) {
    if (error.code !== "ENOENT") throw error;
  }
  try { await rename(staging, destination); }
  catch (error) {
    if (replaced) await rename(backup, destination);
    throw error;
  }
  if (replaced) await rm(backup, { recursive: true, force: true });
  console.log("Windows avatar ready", destination);
} finally {
  if (workspace) await rm(workspace, { recursive: true, force: true, maxRetries: 3 });
  await rm(staging, { recursive: true, force: true });
}

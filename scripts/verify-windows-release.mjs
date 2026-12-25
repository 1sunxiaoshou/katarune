import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { createReadStream, readFileSync, statSync } from "node:fs";
import { join, resolve } from "node:path";
import { pathToFileURL } from "node:url";
import { extractFile } from "@electron/asar";
import { parseUpdateInfo } from "electron-updater/out/providers/Provider.js";
import githubRelease from "../src/shared/githubRelease.json" with { type: "json" };

const root = resolve(import.meta.dirname, "..");
const readJson = file => JSON.parse(readFileSync(file, "utf8"));

export function readReleasePackage(directory = root) {
  const pkg = readJson(join(directory, "package.json"));
  if (typeof pkg.version !== "string" || pkg.version.length > 64 ||
      !/^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$/.test(pkg.version) ||
      pkg.version.trim() !== pkg.version) {
    throw new Error("package.json must define a MAJOR.MINOR.PATCH product version.");
  }
  const lock = readJson(join(directory, "package-lock.json"));
  if (lock.version !== pkg.version || lock.packages?.[""]?.version !== pkg.version) {
    throw new Error("package-lock.json versions must match package.json. Use npm version to update them together.");
  }
  return pkg;
}

export function verifyWindowsPayloadVersion(resources, pkg) {
  const packed = JSON.parse(extractFile(join(resources, "app.asar"), "package.json").toString("utf8"));
  if (packed.version !== pkg.version) throw new Error("The Windows payload version is stale. Rebuild win-unpacked first.");
  const avatarVersion = readFileSync(join(resources, "avatar", "app-version.txt"), "utf8").trim();
  if (avatarVersion !== pkg.version) throw new Error("The packaged Unity Player version is stale. Rebuild win-unpacked first.");
  const feed = readJson(join(resources, "app-update.yml"));
  if (feed.provider !== "github" || feed.owner !== githubRelease.owner || feed.repo !== githubRelease.repo ||
      feed.updaterCacheDirName !== "katarune-runtime-v1-updater") {
    throw new Error("The Windows payload has an invalid update configuration. Rebuild win-unpacked first.");
  }
}

export async function verifyWindowsReleaseArtifacts(directory, version) {
  const metadataPath = join(directory, "latest.yml");
  // Interpret the metadata with the same parser used by the Windows updater.
  const info = parseUpdateInfo(readFileSync(metadataPath, "utf8"), "latest.yml", pathToFileURL(metadataPath));
  const file = Array.isArray(info?.files) && info.files.length === 1 ? info.files[0] : null;
  if (info?.version !== version || typeof file?.url !== "string" ||
      !/^[a-zA-Z0-9._-]+\.exe$/.test(file.url) || !file.url.endsWith(`-Setup-${version}.exe`) ||
      info.path !== file.url || info.sha512 !== file.sha512) {
    throw new Error("latest.yml must describe the installer for the current product version.");
  }
  const installer = join(directory, file.url);
  const size = statSync(installer, { throwIfNoEntry: false });
  const blockmap = statSync(`${installer}.blockmap`, { throwIfNoEntry: false });
  if (!size?.isFile() || size.size === 0 || size.size !== file.size || !blockmap?.isFile() || blockmap.size === 0) {
    throw new Error("The installer size or blockmap does not match the release requirements.");
  }
  const hash = createHash("sha512");
  for await (const chunk of createReadStream(installer)) hash.update(chunk);
  if (hash.digest("base64") !== file.sha512) throw new Error("The installer SHA-512 does not match latest.yml.");
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  const pkg = readReleasePackage();
  const expectedTag = `v${pkg.version}`;
  if (process.argv.length !== 3 || process.argv[2] !== expectedTag) {
    throw new Error(`Run npm run release:verify -- ${expectedTag} with the matching local release tag.`);
  }
  const git = ref => execFileSync("git", ["rev-parse", "--verify", ref], { cwd: root, encoding: "utf8" }).trim();
  if (git(`refs/tags/${expectedTag}^{commit}`) !== git("HEAD")) {
    throw new Error(`${expectedTag} must point to the checked-out release commit.`);
  }
  const dist = join(root, "dist");
  verifyWindowsPayloadVersion(join(dist, "win-unpacked", "resources"), pkg);
  await verifyWindowsReleaseArtifacts(dist, pkg.version);
  console.log(`Windows release versions and artifacts verified for ${expectedTag}.`);
}

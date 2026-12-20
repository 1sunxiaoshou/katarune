import { createReadStream, createWriteStream, existsSync } from "node:fs";
import { mkdir, open, stat } from "node:fs/promises";
import { createHash } from "node:crypto";
import { dirname, join } from "node:path";
import { Transform } from "node:stream";
import { pipeline } from "node:stream/promises";
import * as yauzl from "yauzl";
import { z } from "zod";
import { nativeIds } from "./nativeRoster.ts";
import { OperationRejected } from "../diagnostics/operationRejected.ts";
import {
  isPackagePath,
  actionPackManifestSchema,
  characterPackageManifestSchema,
} from "../../shared/characterPackages.ts";

export async function hashFile(
  path: string,
  signal: AbortSignal,
): Promise<string> {
  const hash = createHash("sha256");
  await pipeline(createReadStream(path), hash, { signal });
  return hash.digest("hex");
}
// Legacy development samples have no native release manifest. Restrict these to local builds.
export async function trustedPrefab(
  directory: string | undefined,
  digest: string,
  signal: AbortSignal,
): Promise<string> {
  if (directory) {
    for (const id of nativeIds) {
      const path = join(directory, id + ".prefab.bundle");
      if (existsSync(path) && await hashFile(path, signal) === digest) return path;
    }
  }
  throw new OperationRejected("unsupported-media", "仅开发环境允许安装本机构建的原生人物。");
}

export async function copyAndHashFile(
  sourcePath: string,
  destinationPath: string,
  signal: AbortSignal,
): Promise<string> {
  const hash = createHash("sha256");
  const tap = new Transform({
    transform(chunk, _encoding, callback) {
      hash.update(chunk);
      callback(null, chunk);
    },
  });
  await pipeline(
    createReadStream(sourcePath),
    tap,
    createWriteStream(destinationPath),
    { signal },
  );
  return hash.digest("hex");
}
export function parsePackageManifest(source: string) {
  const raw = parseUniqueJson(source);
  if (raw !== null && typeof raw === "object" && !Array.isArray(raw) && "kind" in raw && raw.kind === "actions") {
    throw new OperationRejected("unsupported-media", "这是动作包，请在「角色 → 动作」中点击「导入动作」。");
  }
  return characterPackageManifestSchema.parse(raw);
}
export function parseActionPackManifest(source: string) {
  const raw = parseUniqueJson(source);
  if (
    raw !== null &&
    typeof raw === "object" &&
    !Array.isArray(raw) &&
    !("kind" in raw) &&
    ("model" in raw || "portrait" in raw)
  ) {
    throw new OperationRejected("unsupported-media", "这是完整角色包，请在底部操作栏使用「导入角色」。");
  }
  return actionPackManifestSchema.parse(raw);
}
const cameraGlbHeaderSchema = z.object({
  asset: z.object({ version: z.literal("2.0") }),
  nodes: z.array(z.object({}).passthrough()).min(1).max(4096),
  cameras: z.array(z.object({ type: z.enum(["perspective", "orthographic"]) }).passthrough()).min(1).max(256),
  buffers: z.array(z.object({ byteLength: z.number().int().nonnegative(), uri: z.string().optional() })).max(1).optional(),
  images: z.array(z.object({ uri: z.string().optional() }).passthrough()).max(256).optional(),
});
export function validateCameraGlb(bytes: Uint8Array): void {
  const fail = () => new OperationRejected("invalid-input", "镜头需要不超过 16 MiB 的自包含 glTF 2.0 GLB 文件。");
  if (bytes.byteLength < 20 || bytes.byteLength > 16 * 1024 ** 2) throw fail();
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  if (view.getUint32(0, true) !== 0x46546c67 || view.getUint32(4, true) !== 2 || view.getUint32(8, true) !== bytes.byteLength) throw fail();
  let offset = 12, jsonSeen = false, binSeen = false;
  while (offset < bytes.byteLength) {
    if (offset + 8 > bytes.byteLength) throw fail();
    const length = view.getUint32(offset, true), type = view.getUint32(offset + 4, true);
    if (length % 4 || length > bytes.byteLength - offset - 8) throw fail();
    if (!jsonSeen && (offset !== 12 || type !== 0x4e4f534a)) throw fail();
    if (type === 0x4e4f534a) {
      if (jsonSeen) throw fail();
      const source = new TextDecoder("utf-8", { fatal: true }).decode(bytes.subarray(offset + 8, offset + 8 + length));
      const document = cameraGlbHeaderSchema.parse(parseUniqueJson(source));
      if (document.buffers?.some(buffer => buffer.uri !== undefined) || document.images?.some(image => image.uri !== undefined)) throw fail();
      jsonSeen = true;
    } else if (type === 0x004e4942) {
      if (binSeen) throw fail();
      binSeen = true;
    }
    offset += 8 + length;
  }
  if (!jsonSeen) throw fail();
}

const vrmaHeaderSchema = z.object({
  asset: z.object({ version: z.literal("2.0") }),
  animations: z.array(z.object({}).passthrough()).min(1),
  extensions: z.object({
    VRMC_vrm_animation: z.object({}).passthrough(),
  }).passthrough(),
  buffers: z.array(z.object({ byteLength: z.number().int().nonnegative(), uri: z.string().optional() })).max(1).optional(),
  images: z.array(z.object({ uri: z.string().optional() }).passthrough()).max(256).optional(),
});

export function validateVrmaGlb(bytes: Uint8Array): void {
  const fail = () => new OperationRejected("unsupported-media", "动作文件不是有效的 VRMA 1.0 格式，请检查文件。");
  if (bytes.byteLength < 20 || bytes.byteLength > 128 * 1024 ** 2) throw fail();
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  if (view.getUint32(0, true) !== 0x46546c67 || view.getUint32(4, true) !== 2 || view.getUint32(8, true) !== bytes.byteLength) throw fail();
  let offset = 12, jsonSeen = false, binSeen = false;
  while (offset < bytes.byteLength) {
    if (offset + 8 > bytes.byteLength) throw fail();
    const length = view.getUint32(offset, true), type = view.getUint32(offset + 4, true);
    if (length % 4 || length > bytes.byteLength - offset - 8) throw fail();
    if (!jsonSeen && (offset !== 12 || type !== 0x4e4f534a)) throw fail();
    if (type === 0x4e4f534a) {
      if (jsonSeen) throw fail();
      let document: z.infer<typeof vrmaHeaderSchema>;
      try {
        const source = new TextDecoder("utf-8", { fatal: true }).decode(bytes.subarray(offset + 8, offset + 8 + length));
        document = vrmaHeaderSchema.parse(parseUniqueJson(source));
      } catch {
        throw fail();
      }
      if (document.buffers?.some(buffer => buffer.uri !== undefined) || document.images?.some(image => image.uri !== undefined)) throw fail();
      jsonSeen = true;
    } else if (type === 0x004e4942) {
      if (binSeen) throw fail();
      binSeen = true;
    }
    offset += 8 + length;
  }
  if (!jsonSeen) throw fail();
}

export async function validateVrmaFile(path: string, fileSize: number): Promise<void> {
  const fail = () => new OperationRejected("unsupported-media", "动作文件不是有效的 VRMA 1.0 格式，请检查文件。");
  if (fileSize < 20 || fileSize > 128 * 1024 ** 2) throw fail();
  const handle = await open(path, "r");
  try {
    const header = Buffer.alloc(20);
    if ((await handle.read(header, 0, 20, 0)).bytesRead !== 20) throw fail();
    const magic = header.readUInt32LE(0);
    const version = header.readUInt32LE(4);
    const totalLength = header.readUInt32LE(8);
    const jsonLength = header.readUInt32LE(12);
    const jsonType = header.readUInt32LE(16);
    if (magic !== 0x46546c67 || version !== 2 || totalLength !== fileSize || jsonType !== 0x4e4f534a) throw fail();
    if (jsonLength === 0 || jsonLength % 4 !== 0 || jsonLength > 16 * 1024 ** 2 || 20 + jsonLength > fileSize) throw fail();
    const jsonBuffer = Buffer.alloc(jsonLength);
    if ((await handle.read(jsonBuffer, 0, jsonLength, 20)).bytesRead !== jsonLength) throw fail();
    let document: z.infer<typeof vrmaHeaderSchema>;
    try {
      const source = new TextDecoder("utf-8", { fatal: true }).decode(jsonBuffer);
      document = vrmaHeaderSchema.parse(parseUniqueJson(source));
    } catch {
      throw fail();
    }
    if (document.buffers?.some(buffer => buffer.uri !== undefined) || document.images?.some(image => image.uri !== undefined)) throw fail();
    let offset = 20 + jsonLength;
    let binSeen = false;
    const chunkHeader = Buffer.alloc(8);
    while (offset < fileSize) {
      if (offset + 8 > fileSize || (await handle.read(chunkHeader, 0, 8, offset)).bytesRead !== 8) throw fail();
      const length = chunkHeader.readUInt32LE(0);
      const type = chunkHeader.readUInt32LE(4);
      if (length % 4 !== 0 || length > fileSize - offset - 8) throw fail();
      if (type === 0x4e4f534a) throw fail();
      if (type === 0x004e4942) {
        if (binSeen) throw fail();
        binSeen = true;
      }
      offset += 8 + length;
    }
  } finally {
    await handle.close();
  }
}

export async function validateAudioFileHeader(path: string, extension: string): Promise<void> {
  const fail = () => new OperationRejected("unsupported-media", "配乐文件格式无效或与扩展名不匹配。");
  const handle = await open(path, "r");
  try {
    const head = Buffer.alloc(16);
    const { bytesRead } = await handle.read(head, 0, 16, 0);
    if (bytesRead < 4) throw fail();
    const ascii = (start: number, end: number) => head.subarray(start, end).toString("ascii");
    if (extension === ".wav") {
      if (bytesRead < 12 || ascii(0, 4) !== "RIFF" || ascii(8, 12) !== "WAVE") throw fail();
    } else if (extension === ".ogg") {
      if (ascii(0, 4) !== "OggS") throw fail();
    } else if (extension === ".flac") {
      if (ascii(0, 4) !== "fLaC") throw fail();
    } else if (extension === ".aif" || extension === ".aiff") {
      if (bytesRead < 12 || ascii(0, 4) !== "FORM" || (ascii(8, 12) !== "AIFF" && ascii(8, 12) !== "AIFC")) throw fail();
    } else if (extension === ".m4a") {
      if (bytesRead < 8 || ascii(4, 8) !== "ftyp") throw fail();
    } else if (extension === ".mp3") {
      const id3 = ascii(0, 3) === "ID3";
      const frameSync = head[0] === 0xff && (head[1]! & 0xe0) === 0xe0;
      if (!id3 && !frameSync) throw fail();
    } else if (extension === ".aac") {
      const adts = head[0] === 0xff && (head[1]! & 0xf0) === 0xf0;
      const adif = ascii(0, 4) === "ADIF";
      if (!adts && !adif) throw fail();
    } else {
      throw fail();
    }
  } finally {
    await handle.close();
  }
}
export function parseUniqueJson(source: string): unknown {
  const value: unknown = JSON.parse(source);
  // JSON.parse accepts duplicate keys; authors must not depend on last-key-wins.
  const stack: (Set<string> | null)[] = [];
  for (const match of source.matchAll(/"(?:\\.|[^"\\])*"|[{}\[\]]/g)) {
    const token = match[0];
    if (token === "{") stack.push(new Set());
    else if (token === "[") stack.push(null);
    else if (token === "}" || token === "]") stack.pop();
    else if (
      source
        .slice(match.index + token.length)
        .trimStart()
        .startsWith(":")
    ) {
      const keys = stack.at(-1);
      const key = JSON.parse(token) as string;
      if (keys?.has(key)) throw new Error(`清单重复字段：${key}`);
      keys?.add(key);
    }
  }
  return value;
}

export function validatePackageSrt(bytes: Uint8Array): number {
  if (bytes.byteLength === 0 || bytes.byteLength > 1024 ** 2)
    throw new OperationRejected("invalid-input", "舞蹈字幕必须为不超过 1 MiB 的 SRT 文件。");
  let source: string;
  try { source = new TextDecoder("utf-8", { fatal: true }).decode(bytes); }
  catch { throw new OperationRejected("invalid-input", "舞蹈字幕必须使用 UTF-8 编码。"); }
  source = source.replace(/^\uFEFF/, "").replace(/\r\n?/g, "\n");
  if (/[\u0000-\u0009\u000b-\u001f\u007f]/.test(source))
    throw new OperationRejected("invalid-input", "舞蹈字幕包含不支持的控制字符。");
  const blocks = source.replace(/^ +$/gm, "").trim().split(/\n{2,}/);
  if (blocks.length > 4096) throw new OperationRejected("invalid-input", "舞蹈字幕最多包含 4096 条。");
  let previousId = 0, previousEnd = 0;
  const time = (hours: string, minutes: string, seconds: string, milliseconds: string) =>
    Number(hours) * 3600 + Number(minutes) * 60 + Number(seconds) + Number(milliseconds) / 1000;
  for (const block of blocks) {
    const [identifier, timeline, ...lines] = block.split("\n");
    const id = Number(identifier?.trim());
    const timing = timeline?.trim().match(/^(\d{2}):([0-5]\d):([0-5]\d),(\d{3}) *--> *(\d{2}):([0-5]\d):([0-5]\d),(\d{3})$/);
    if (!identifier || !/^[1-9]\d*$/.test(identifier.trim()) || !Number.isInteger(id) || id > 2147483647
        || (previousId === 0 ? id !== 1 : id <= previousId) || !timing)
      throw new OperationRejected("invalid-input", "舞蹈字幕的编号或 SRT 时间格式无效。");
    const start = time(timing[1]!, timing[2]!, timing[3]!, timing[4]!);
    const end = time(timing[5]!, timing[6]!, timing[7]!, timing[8]!);
    const text = lines.join("\n").trim();
    if (end <= start || start < previousEnd || end > 3600)
      throw new OperationRejected("invalid-input", "舞蹈字幕时间必须递增、不重叠且不超过一小时。");
    if (!text || [...text].length > 1000)
      throw new OperationRejected("invalid-input", "每条舞蹈字幕必须包含 1–1000 个字符。");
    previousId = id; previousEnd = end;
  }
  return previousEnd;
}
export async function extractPackage(
  path: string,
  destination: string,
  signal: AbortSignal,
  progress: (files: number) => void,
): Promise<string[]> {
  if ((await stat(path)).size > 1024 ** 3)
    throw new Error("角色包超过 1 GiB。");
  const zip = await new Promise<yauzl.ZipFile>((resolve, reject) =>
    yauzl.open(
      path,
      { lazyEntries: true, strictFileNames: true, validateEntrySizes: true },
      (error, archive) =>
        error || !archive
          ? reject(error ?? new Error("无效 ZIP"))
          : resolve(archive),
    ),
  );
  const names = new Set<string>();
  const directories = new Set<string>();
  const regularFiles = new Set<string>();
  const files: string[] = [];
  let total = 0;
  let entries = 0;
  try {
    while (true) {
      signal.throwIfAborted();
      const entry = await new Promise<yauzl.Entry | null>((resolve, reject) => {
        const cleanup = () => {
          zip.off("entry", onEntry);
          zip.off("end", onEnd);
          zip.off("error", onError);
          signal.removeEventListener("abort", onAbort);
        };
        const onEntry = (value: yauzl.Entry) => {
          cleanup();
          resolve(value);
        };
        const onEnd = () => {
          cleanup();
          resolve(null);
        };
        const onError = (error: Error) => {
          cleanup();
          reject(error);
        };
        const onAbort = () => {
          cleanup();
          reject(signal.reason);
        };
        zip.once("entry", onEntry);
        zip.once("end", onEnd);
        zip.once("error", onError);
        signal.addEventListener("abort", onAbort, { once: true });
        zip.readEntry();
      });
      if (!entry) break;
      if (++entries > 2048) throw new Error("ZIP 条目过多。");
      const directory = entry.fileName.endsWith("/");
      const name = directory ? entry.fileName.slice(0, -1) : entry.fileName;
      if (!isPackagePath(name)) throw new Error("角色包包含非法路径。");
      const key = name.toLowerCase();
      if (names.has(key)) throw new Error("角色包包含重复路径。");
      names.add(key);
      if (!directory && directories.has(key))
        throw new Error("角色包包含文件与目录冲突。");
      const components = key.split("/");
      for (let depth = 1; depth < components.length; depth++) {
        const parent = components.slice(0, depth).join("/");
        if (regularFiles.has(parent))
          throw new Error("角色包包含文件与目录冲突。");
        directories.add(parent);
      }
      if (directory) directories.add(key);
      else regularFiles.add(key);
      const mode = (entry.externalFileAttributes >>> 16) & 0xf000;
      if (
        (mode && mode !== (directory ? 0x4000 : 0x8000)) ||
        entry.isEncrypted()
      )
        throw new Error("不支持链接、特殊文件或加密 ZIP。");
      if (directory) {
        await mkdir(join(destination, name), { recursive: true });
        continue;
      }
      if (files.length >= 1024 || entry.uncompressedSize > 512 * 1024 ** 2)
        throw new Error("资源数量或单个文件过大。");
      const target = join(destination, name);
      await mkdir(dirname(target), { recursive: true });
      const stream = await new Promise<import("node:stream").Readable>(
        (resolve, reject) =>
          zip.openReadStream(entry, (error, stream) =>
            error || !stream ? reject(error) : resolve(stream),
          ),
      );
      await pipeline(
        stream,
        new Transform({
          transform(chunk: Buffer, _encoding, callback) {
            total += chunk.length;
            callback(
              total > 2 * 1024 ** 3 ? new Error("解压总量超过 2 GiB。") : null,
              chunk,
            );
          },
        }),
        createWriteStream(target, { flags: "wx" }),
        { signal },
      );
      files.push(name);
      progress(files.length);
    }
    return files;
  } finally {
    zip.close();
  }
}

export function readImageHeader(bytes: Buffer): {
  width: number;
  height: number;
  mime: string;
} {
  if (
    bytes.length >= 24 &&
    bytes.subarray(0, 8).equals(Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]))
  )
    return {
      width: bytes.readUInt32BE(16),
      height: bytes.readUInt32BE(20),
      mime: "image/png",
    };
  if (
    bytes.length >= 12 &&
    bytes.subarray(0, 4).toString() === "RIFF" &&
    bytes.subarray(8, 12).toString() === "WEBP"
  ) {
    const kind = bytes.subarray(12, 16).toString();
    if (kind === "VP8X" && bytes.length >= 30)
      return {
        width: 1 + bytes.readUIntLE(24, 3),
        height: 1 + bytes.readUIntLE(27, 3),
        mime: "image/webp",
      };
    if (
      kind === "VP8 " &&
      bytes.length >= 30 &&
      bytes.subarray(23, 26).equals(Buffer.from([157, 1, 42]))
    )
      return {
        width: bytes.readUInt16LE(26) & 0x3fff,
        height: bytes.readUInt16LE(28) & 0x3fff,
        mime: "image/webp",
      };
    if (kind === "VP8L" && bytes.length >= 25 && bytes[20] === 0x2f) {
      const n = bytes.readUInt32LE(21);
      return {
        width: (n & 0x3fff) + 1,
        height: ((n >>> 14) & 0x3fff) + 1,
        mime: "image/webp",
      };
    }
  }
  if (bytes[0] === 0xff && bytes[1] === 0xd8) {
    let offset = 2;
    while (offset + 4 <= bytes.length) {
      if (bytes[offset++] !== 0xff) break;
      while (bytes[offset] === 0xff) offset++;
      const marker = bytes[offset++];
      if (marker === 0xd9 || marker === 0xda || marker === undefined) break;
      const size = bytes.readUInt16BE(offset);
      if (size < 2 || offset + size > bytes.length) break;
      if (
        [
          0xc0, 0xc1, 0xc2, 0xc3, 0xc5, 0xc6, 0xc7, 0xc9, 0xca, 0xcb, 0xcd,
          0xce, 0xcf,
        ].includes(marker) &&
        size >= 8
      )
        return {
          width: bytes.readUInt16BE(offset + 5),
          height: bytes.readUInt16BE(offset + 3),
          mime: "image/jpeg",
        };
      offset += size;
    }
  }
  throw new Error("无法读取图片尺寸或图片格式不支持。");
}

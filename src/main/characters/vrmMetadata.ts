import { open, stat } from "node:fs/promises";
import { basename, extname } from "node:path";
import { OperationRejected } from "../diagnostics/operationRejected.ts";
import { readImageHeader } from "./packageArchive.ts";

export interface VrmModelMetadata {
  name: string;
  version: string;
  author: string | null;
  license: string | null;
  thumbnail: { bytes: Buffer; mimeType: string } | null;
}

const MAX_VRM_BYTES = 512 * 1024 ** 2;
const MAX_JSON_CHUNK_BYTES = 16 * 1024 ** 2;
const MAX_THUMBNAIL_BYTES = 10 * 1024 ** 2;
const SEMVER_RE = /^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$/;

function sanitizeText(value: unknown, maxChars: number, multiline = false): string | null {
  if (typeof value !== "string") return null;
  const cleaned = value
    .replace(multiline ? /[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/g : /[\u0000-\u001f\u007f]/g, " ")
    .trim();
  if (!cleaned) return null;
  return [...cleaned].slice(0, maxChars).join("");
}

function normalizeSemver(rawVersion: string | null): string {
  if (!rawVersion) return "1.0.0";
  if (SEMVER_RE.test(rawVersion)) return rawVersion;
  const parts = rawVersion.replace(/^v/i, "").match(/^(\d+)(?:\.(\d+))?(?:\.(\d+))?$/);
  if (!parts) return "1.0.0";
  return `${Number(parts[1])}.${Number(parts[2] ?? 0)}.${Number(parts[3] ?? 0)}`;
}

function readExact(
  handle: Awaited<ReturnType<typeof open>>,
  length: number,
  position: number,
): Promise<Buffer> {
  const buffer = Buffer.alloc(length);
  return handle.read(buffer, 0, length, position).then(({ bytesRead }) => {
    if (bytesRead !== length) {
      throw new OperationRejected("invalid-input", "VRM 文件已损坏或内容不完整。");
    }
    return buffer;
  });
}

export async function withVrmDocument<T>(
  filePath: string,
  read: (
    document: Record<string, unknown>,
    handle: Awaited<ReturnType<typeof open>>,
    binOffset: number,
    size: number,
  ) => Promise<T> | T,
): Promise<T> {
  const info = await stat(filePath);
  if (!info.isFile() || info.size < 20 || info.size > MAX_VRM_BYTES) {
    throw new OperationRejected("invalid-input", "VRM 文件大小必须在 20 字节到 512 MiB 之间。");
  }

  const handle = await open(filePath, "r");
  try {
    const header = await readExact(handle, 12, 0);
    const magic = header.readUInt32LE(0);
    const version = header.readUInt32LE(4);
    const declaredLength = header.readUInt32LE(8);
    if (magic !== 0x46546c67 || version !== 2 || declaredLength !== info.size) {
      throw new OperationRejected("unsupported-media", "无效的 glTF 2.0 / VRM 文件头。");
    }

    const jsonHeader = await readExact(handle, 8, 12);
    const jsonLength = jsonHeader.readUInt32LE(0);
    const jsonType = jsonHeader.readUInt32LE(4);
    if (
      jsonType !== 0x4e4f534a ||
      jsonLength === 0 ||
      jsonLength % 4 !== 0 ||
      jsonLength > MAX_JSON_CHUNK_BYTES ||
      20 + jsonLength > info.size
    ) {
      throw new OperationRejected("invalid-input", "无效的 VRM JSON 区块。");
    }

    const jsonBytes = await readExact(handle, jsonLength, 20);
    let document: Record<string, unknown>;
    try {
      const parsed: unknown = JSON.parse(new TextDecoder("utf-8", { fatal: true }).decode(jsonBytes));
      if (parsed === null || typeof parsed !== "object" || Array.isArray(parsed)) {
        throw new Error("invalid root");
      }
      document = parsed as Record<string, unknown>;
    } catch {
      throw new OperationRejected("invalid-input", "VRM 元数据 JSON 解析失败。");
    }

    return await read(document, handle, 20 + jsonLength, info.size);
  } finally {
    await handle.close();
  }
}

function jsonObject(value: unknown): Record<string, unknown> | null {
  return value !== null && typeof value === "object" && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

export function readLegacyVrmInfo(filePath: string): Promise<{ license: string | null } | null> {
  return withVrmDocument(filePath, (document) => {
    const extensions = jsonObject(document.extensions);
    const legacy = jsonObject(extensions?.VRM);
    if (!legacy || extensions?.VRMC_vrm !== undefined) return null;
    const meta = jsonObject(legacy.meta);
    const license = [meta?.licenseName, meta?.otherLicenseUrl, meta?.otherPermissionUrl]
      .map((value) => sanitizeText(value, 2000, true))
      .filter((value): value is string => value !== null);
    return { license: sanitizeText([...new Set(license)].join("\n"), 2000, true) };
  });
}

export function readVrmMetadata(filePath: string): Promise<VrmModelMetadata> {
  return withVrmDocument(filePath, async (document, handle, binOffset, size) => {
    const extensions = jsonObject(document.extensions) ?? {};
    const vrmc = jsonObject(extensions.VRMC_vrm);
    if (!vrmc) {
      if (extensions.VRM !== undefined) {
        throw new OperationRejected("unsupported-media", "VRM 0.x 模型必须先转换为 VRM 1.0。");
      }
      throw new OperationRejected("unsupported-media", "模型缺少 VRM 1.0 标识（VRMC_vrm）。");
    }
    if (typeof vrmc.specVersion === "string" && !vrmc.specVersion.startsWith("1.")) {
      throw new OperationRejected("unsupported-media", "当前仅支持 VRM 1.0 模型。");
    }

    const meta = jsonObject(vrmc.meta) ?? {};
    const fallbackName = sanitizeText(basename(filePath, extname(filePath)), 80) ?? "未命名模型";
    const name = sanitizeText(meta.name, 80) ?? fallbackName;
    const modelVersion = normalizeSemver(sanitizeText(meta.version, 32));
    const authors = Array.isArray(meta.authors)
      ? meta.authors
          .map((item) => sanitizeText(item, 80))
          .filter((item): item is string => item !== null)
      : [];
    const author = sanitizeText(authors.join(", "), 200);
    const license =
      sanitizeText(meta.otherLicenseUrl, 2000, true) ??
      sanitizeText(meta.licenseUrl, 2000, true) ??
      sanitizeText(meta.copyrightInformation, 2000, true);

    let thumbnail: { bytes: Buffer; mimeType: string } | null = null;
    if (typeof meta.thumbnailImage === "number" && Number.isInteger(meta.thumbnailImage) && binOffset + 8 <= size) {
      const binHeader = await readExact(handle, 8, binOffset);
      const binLength = binHeader.readUInt32LE(0);
      const binType = binHeader.readUInt32LE(4);
      if (binType === 0x004e4942 && binOffset + 8 + binLength <= size) {
        const images = Array.isArray(document.images) ? document.images : [];
        const bufferViews = Array.isArray(document.bufferViews) ? document.bufferViews : [];
        const imageDef = images[meta.thumbnailImage];
        if (
          imageDef !== null &&
          typeof imageDef === "object" &&
          typeof (imageDef as Record<string, unknown>).bufferView === "number"
        ) {
          const viewIndex = (imageDef as Record<string, unknown>).bufferView as number;
          const viewDef = bufferViews[viewIndex];
          if (viewDef !== null && typeof viewDef === "object") {
            const viewRecord = viewDef as Record<string, unknown>;
            const byteOffset = typeof viewRecord.byteOffset === "number" ? viewRecord.byteOffset : 0;
            const byteLength = typeof viewRecord.byteLength === "number" ? viewRecord.byteLength : 0;
            if (
              byteOffset >= 0 &&
              byteLength > 0 &&
              byteLength <= MAX_THUMBNAIL_BYTES &&
              byteOffset + byteLength <= binLength
            ) {
              try {
                const bytes = await readExact(handle, byteLength, binOffset + 8 + byteOffset);
                const imageHeader = readImageHeader(bytes);
                if (
                  imageHeader.width >= 1 &&
                  imageHeader.height >= 1 &&
                  imageHeader.width <= 4096 &&
                  imageHeader.height <= 4096
                ) {
                  thumbnail = { bytes, mimeType: imageHeader.mime };
                }
              } catch {
                // Ignore malformed embedded thumbnails; the model itself may still be valid.
              }
            }
          }
        }
      }
    }

    return {
      name,
      version: modelVersion,
      author,
      license,
      thumbnail,
    };
  });
}

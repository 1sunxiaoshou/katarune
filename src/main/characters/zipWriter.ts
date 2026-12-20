import { createReadStream, createWriteStream } from "node:fs";
import { copyFile, mkdir, mkdtemp, rename, rm, stat } from "node:fs/promises";
import { dirname, extname, join } from "node:path";
import { Transform } from "node:stream";
import { pipeline } from "node:stream/promises";
import { crc32, createDeflateRaw, deflateRawSync } from "node:zlib";
import { isPackagePath } from "../../shared/characterPackages.ts";

export type ZipWriteEntry =
  | { name: string; data: Buffer | string }
  | { name: string; filePath: string };

const MAX_ZIP_BYTES = 1024 ** 3;
const MAX_UNCOMPRESSED_BYTES = 2 * 1024 ** 3;
const MAX_ENTRY_BYTES = 512 * 1024 ** 2;
const ALREADY_COMPRESSED_EXTENSIONS = new Set([
  ".png",
  ".jpg",
  ".jpeg",
  ".webp",
  ".mp3",
  ".ogg",
  ".aac",
  ".m4a",
  ".flac",
  ".bundle",
]);

interface CentralEntry {
  nameBuffer: Buffer;
  method: 0 | 8;
  crc: number;
  compressedSize: number;
  uncompressedSize: number;
  offset: number;
}

async function writeChunk(
  stream: NodeJS.WritableStream,
  chunk: Buffer,
): Promise<void> {
  if (stream.write(chunk)) return;
  await new Promise<void>((resolve, reject) => {
    const onDrain = () => {
      cleanup();
      resolve();
    };
    const onError = (error: Error) => {
      cleanup();
      reject(error);
    };
    const cleanup = () => {
      stream.off("drain", onDrain);
      stream.off("error", onError);
    };
    stream.once("drain", onDrain);
    stream.once("error", onError);
  });
}

async function measureAndHashFile(
  filePath: string,
  signal?: AbortSignal,
): Promise<{ crc: number; size: number }> {
  let crc = 0;
  let size = 0;
  for await (const rawChunk of createReadStream(filePath)) {
    signal?.throwIfAborted();
    const chunk = Buffer.isBuffer(rawChunk) ? rawChunk : Buffer.from(rawChunk);
    size += chunk.length;
    if (size > MAX_ENTRY_BYTES) {
      throw new Error(`导出资源超过单文件上限：${filePath}`);
    }
    crc = crc32(chunk, crc);
  }
  return { crc: crc >>> 0, size };
}

async function deflateFileToTemp(
  filePath: string,
  tempFilePath: string,
  signal?: AbortSignal,
): Promise<{ crc: number; uncompressedSize: number; compressedSize: number }> {
  let crc = 0;
  let uncompressedSize = 0;
  const counter = new Transform({
    transform(chunk: Buffer, _encoding, callback) {
      uncompressedSize += chunk.length;
      if (uncompressedSize > MAX_ENTRY_BYTES) {
        callback(new Error(`导出资源超过单文件上限：${filePath}`));
        return;
      }
      crc = crc32(chunk, crc);
      callback(null, chunk);
    },
  });
  await pipeline(
    createReadStream(filePath),
    counter,
    createDeflateRaw(),
    createWriteStream(tempFilePath, { flags: "wx" }),
    { signal },
  );
  const compressedSize = (await stat(tempFilePath)).size;
  return {
    crc: crc >>> 0,
    uncompressedSize,
    compressedSize,
  };
}

function buildLocalHeader(entry: Omit<CentralEntry, "offset">): Buffer {
  const header = Buffer.alloc(30);
  header.writeUInt32LE(0x04034b50, 0);
  header.writeUInt16LE(20, 4);
  header.writeUInt16LE(0x0800, 6);
  header.writeUInt16LE(entry.method, 8);
  header.writeUInt32LE(entry.crc, 14);
  header.writeUInt32LE(entry.compressedSize, 18);
  header.writeUInt32LE(entry.uncompressedSize, 22);
  header.writeUInt16LE(entry.nameBuffer.length, 26);
  return header;
}

function buildCentralHeader(entry: CentralEntry): Buffer {
  const header = Buffer.alloc(46);
  header.writeUInt32LE(0x02014b50, 0);
  header.writeUInt16LE(0x0314, 4);
  header.writeUInt16LE(20, 6);
  header.writeUInt16LE(0x0800, 8);
  header.writeUInt16LE(entry.method, 10);
  header.writeUInt32LE(entry.crc, 16);
  header.writeUInt32LE(entry.compressedSize, 20);
  header.writeUInt32LE(entry.uncompressedSize, 24);
  header.writeUInt16LE(entry.nameBuffer.length, 28);
  header.writeUInt32LE((0o100644 << 16) >>> 0, 38);
  header.writeUInt32LE(entry.offset, 42);
  return header;
}

export async function writePackageZip(
  entries: readonly ZipWriteEntry[],
  destinationPath: string,
  stagingDir: string,
  signal?: AbortSignal,
): Promise<void> {
  if (entries.length > 1024) {
    throw new Error("导出资源文件数量超过 1024 个上限。");
  }
  const seen = new Set<string>();
  for (const entry of entries) {
    if (!entry.name || entry.name.endsWith("/") || !isPackagePath(entry.name)) {
      throw new Error(`导出路径非法：${entry.name}`);
    }
    const lower = entry.name.toLowerCase();
    if (seen.has(lower)) {
      throw new Error(`导出路径重复：${entry.name}`);
    }
    seen.add(lower);
  }

  await mkdir(stagingDir, { recursive: true });
  const workDir = await mkdtemp(join(stagingDir, "export-"));
  const stagedZipPath = join(workDir, "package.zip");
  const out = createWriteStream(stagedZipPath, { flags: "wx" });
  const centralEntries: CentralEntry[] = [];
  let offset = 0;
  let totalUncompressed = 0;

  try {
    for (let index = 0; index < entries.length; index++) {
      signal?.throwIfAborted();
      const entry = entries[index]!;
      const nameBuffer = Buffer.from(entry.name, "utf8");
      let method: 0 | 8;
      let crc: number;
      let uncompressedSize: number;
      let compressedSize: number;
      let payloadBuffer: Buffer | null = null;
      let payloadFilePath: string | null = null;

      if ("data" in entry) {
        const raw = Buffer.isBuffer(entry.data)
          ? entry.data
          : Buffer.from(entry.data, "utf8");
        uncompressedSize = raw.length;
        if (uncompressedSize > MAX_ENTRY_BYTES) {
          throw new Error(`导出资源超过单文件上限：${entry.name}`);
        }
        crc = crc32(raw) >>> 0;
        const deflated = deflateRawSync(raw);
        if (deflated.length < raw.length) {
          method = 8;
          compressedSize = deflated.length;
          payloadBuffer = deflated;
        } else {
          method = 0;
          compressedSize = raw.length;
          payloadBuffer = raw;
        }
      } else {
        const ext = extname(entry.name).toLowerCase();
        if (ALREADY_COMPRESSED_EXTENSIONS.has(ext)) {
          method = 0;
          const measured = await measureAndHashFile(entry.filePath, signal);
          crc = measured.crc;
          uncompressedSize = measured.size;
          compressedSize = measured.size;
          payloadFilePath = entry.filePath;
        } else {
          method = 8;
          const deflatedTemp = join(workDir, `entry-${index}.deflate`);
          const deflated = await deflateFileToTemp(
            entry.filePath,
            deflatedTemp,
            signal,
          );
          crc = deflated.crc;
          uncompressedSize = deflated.uncompressedSize;
          compressedSize = deflated.compressedSize;
          payloadFilePath = deflatedTemp;
        }
      }

      totalUncompressed += uncompressedSize;
      if (totalUncompressed > MAX_UNCOMPRESSED_BYTES) {
        throw new Error("导出角色包解压总量超过 2 GiB 上限。");
      }

      const localHeader = buildLocalHeader({
        nameBuffer,
        method,
        crc,
        compressedSize,
        uncompressedSize,
      });

      const entryRecord: CentralEntry = {
        nameBuffer,
        method,
        crc,
        compressedSize,
        uncompressedSize,
        offset,
      };
      centralEntries.push(entryRecord);

      await writeChunk(out, localHeader);
      await writeChunk(out, nameBuffer);
      if (payloadBuffer !== null) {
        await writeChunk(out, payloadBuffer);
      } else if (payloadFilePath !== null) {
        for await (const rawChunk of createReadStream(payloadFilePath)) {
          signal?.throwIfAborted();
          const chunk = Buffer.isBuffer(rawChunk)
            ? rawChunk
            : Buffer.from(rawChunk);
          await writeChunk(out, chunk);
        }
        if (method === 8) {
          await rm(payloadFilePath, { force: true });
        }
      }
      offset += localHeader.length + nameBuffer.length + compressedSize;
      if (offset > MAX_ZIP_BYTES) {
        throw new Error("导出角色包压缩体积超过 1 GiB 上限。");
      }
    }

    let centralSize = 0;
    for (const record of centralEntries) {
      const centralHeader = buildCentralHeader(record);
      await writeChunk(out, centralHeader);
      await writeChunk(out, record.nameBuffer);
      centralSize += centralHeader.length + record.nameBuffer.length;
    }

    const eocd = Buffer.alloc(22);
    eocd.writeUInt32LE(0x06054b50, 0);
    eocd.writeUInt16LE(centralEntries.length, 8);
    eocd.writeUInt16LE(centralEntries.length, 10);
    eocd.writeUInt32LE(centralSize, 12);
    eocd.writeUInt32LE(offset, 16);
    await writeChunk(out, eocd);
    if (offset + centralSize + eocd.length > MAX_ZIP_BYTES) {
      throw new Error("导出角色包压缩体积超过 1 GiB 上限。");
    }

    await new Promise<void>((resolve, reject) => {
      out.once("error", reject);
      out.end(resolve);
    });

    signal?.throwIfAborted();
    await mkdir(dirname(destinationPath), { recursive: true });
    try {
      await rename(stagedZipPath, destinationPath);
    } catch (error) {
      if ((error as NodeJS.ErrnoException).code === "EXDEV") {
        await copyFile(stagedZipPath, destinationPath);
      } else {
        throw error;
      }
    }
  } catch (error) {
    out.destroy();
    throw error;
  } finally {
    await rm(workDir, { recursive: true, force: true });
  }
}

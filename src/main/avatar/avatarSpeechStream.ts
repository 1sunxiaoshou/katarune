import { randomUUID } from "node:crypto";
import { createServer, type Socket } from "node:net";
import type { SpeechStreamEvent } from "../ai/streamingSpeech";

export const dialogueStartupPacketCount = 4;
const maxFrameBytes = 8 * 1024 * 1024;
const audioFrameBytes = 16 * 1024;

// One binary pipe per dialogue keeps audio backpressure off the control connection.
export async function createAvatarSpeechStream(signal: AbortSignal, startupPackets = 1) {
  signal.throwIfAborted();
  const name = `katarune-pcm-${randomUUID()}`;
  const server = createServer();
  let socket: Socket | undefined;
  let rejectConnection!: (error: Error) => void;
  const connected = new Promise<Socket>((resolve, reject) => {
    rejectConnection = reject;
    server.on("connection", client => {
      if (socket || signal.aborted) { client.destroy(); return; }
      socket = client;
      client.on("error", () => {});
      resolve(client);
    });
  });
  void connected.catch(() => {});
  const dispose = () => {
    rejectConnection(new Error("Speech transport closed."));
    socket?.destroy();
    server.close();
    signal.removeEventListener("abort", dispose);
  };
  server.on("error", rejectConnection);
  signal.addEventListener("abort", dispose, { once: true });
  try {
    await new Promise<void>((resolve, reject) => {
      server.once("error", reject);
      server.listen(`\\\\.\\pipe\\${name}`, () => { server.removeListener("error", reject); resolve(); });
    });
    signal.throwIfAborted();
  } catch (error) { dispose(); throw error; }
  const frame = async (kind: number, payload: Uint8Array) => {
    signal.throwIfAborted();
    if (payload.length > maxFrameBytes) throw new Error("Speech frame exceeds limit.");
    const client = await connected;
    signal.throwIfAborted();
    const header = Buffer.alloc(5);
    header.writeUInt32LE(payload.length + 1); header[4] = kind;
    await new Promise<void>((resolve, reject) => {
      client.write(Buffer.concat([header, payload]), error => error ? reject(error) : resolve());
    });
  };
  const prebuffered = startupPackets > 1;
  const startupAudio: Uint8Array[] = [];
  let waitingForStartup = prebuffered;
  async function writeAudio(audio: Uint8Array) {
    for (let offset = 0; offset < audio.length; offset += audioFrameBytes) {
      await frame(2, audio.subarray(offset, offset + audioFrameBytes));
    }
  }
  async function flushStartup() {
    waitingForStartup = false;
    const bytes = startupAudio.reduce((size, packet) => size + packet.length, 0);
    // One frame releases the initial PCM together at the Player. Large batches
    // still use bounded frames after all of their startup packets have arrived.
    if (bytes > maxFrameBytes) {
      for (const packet of startupAudio) await writeAudio(packet);
    } else if (bytes) await frame(2, Buffer.concat(startupAudio, bytes));
    startupAudio.length = 0;
  }
  return {
    name, dispose,
    async write(event: SpeechStreamEvent) {
      if (event.type === "audio") {
        if (!event.audio.length) return;
        if (waitingForStartup) {
          startupAudio.push(event.audio);
          if (startupAudio.length === startupPackets) await flushStartup();
        } else await writeAudio(event.audio);
      } else if (event.type === "format") {
        await frame(1, Buffer.from(JSON.stringify({ ...event, prebuffered })));
      } else if (event.type === "alignment") await frame(3, Buffer.from(JSON.stringify(event)));
      else {
        if (waitingForStartup) await flushStartup();
        await frame(4, new Uint8Array());
        socket?.end();
      }
    },
    async fail() {
      await frame(5, new Uint8Array()).catch(() => {});
      socket?.end();
    },
  };
}

import type { UIMessageChunk } from "ai";
import { extractSpokenText } from "../speech/spokenText";

const avatarTools = new Set(["avatar_perform", "avatar_control", "avatar_play", "avatar_action", "set_expression"]);

// Keep the original AI SDK stream in the host. Unity needs dialogue order and
// tool markers only. Tool payloads and provider metadata never cross this pipe.
export class AvatarDialogueRelay {
  private readonly blocks = new Map<string, string>();
  private readonly markers = new Set<string>();

  constructor(private readonly publish: (id: string, text: string) => void) {}

  project(chunk: UIMessageChunk) {
    const type = chunk.type;
    switch (chunk.type) {
      case "text-start":
        this.blocks.set(chunk.id, "");
        return { type, id: chunk.id };
      case "text-delta":
        if (this.blocks.has(chunk.id)) this.blocks.set(chunk.id, this.blocks.get(chunk.id)! + chunk.delta);
        return { type, id: chunk.id, delta: chunk.delta };
      case "text-end":
        return { type, id: chunk.id };
      case "tool-input-available":
        if (!avatarTools.has(chunk.toolName)) return;
        this.markers.add(chunk.toolCallId);
        return { type, toolName: chunk.toolName, toolCallId: chunk.toolCallId };
      case "tool-output-error":
      case "tool-input-error":
      case "tool-output-denied":
        if (this.markers.delete(chunk.toolCallId)) return { type, toolCallId: chunk.toolCallId };
        return;
      case "finish-step":
      case "finish":
      case "abort":
      case "error":
        return { type };
      default:
        return;
    }
  }

  after(chunk: UIMessageChunk) {
    if (chunk.type === "text-end") this.seal(chunk.id);
    if (["finish-step", "finish", "error", "abort"].includes(chunk.type)) this.finish();
  }

  finish() {
    for (const id of this.blocks.keys()) this.seal(id);
  }

  private seal(id: string) {
    const text = this.blocks.get(id);
    if (text === undefined) return;
    this.blocks.delete(id);
    this.publish(id, extractSpokenText(text));
  }
}

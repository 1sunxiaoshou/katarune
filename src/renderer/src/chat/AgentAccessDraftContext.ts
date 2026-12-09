import { createContext, useContext } from "react";
import { createStore } from "zustand/vanilla";
import type { AgentAccessMode } from "../../../shared/agentTools";
import type { ThreadMetadata } from "../../../shared/ipc";

export function createAgentAccessDraftStore() {
  return createStore<{
    modes: ReadonlyMap<string, AgentAccessMode>;
    knownModes: ReadonlyMap<string, AgentAccessMode>;
    setMode: (threadId: string, mode: AgentAccessMode) => void;
    clear: (threadId: string) => void;
    rememberMode: (threadId: string, mode: AgentAccessMode) => void;
    rememberThreads: (threads: readonly Pick<ThreadMetadata, "remoteId" | "accessMode">[]) => void;
  }>((set) => ({
    modes: new Map(),
    knownModes: new Map(),
    setMode: (threadId, mode) => set(({ modes }) => ({ modes: new Map(modes).set(threadId, mode) })),
    clear: (threadId) => set(({ modes }) => {
      const next = new Map(modes);
      next.delete(threadId);
      return { modes: next };
    }),
    rememberMode: (threadId, mode) => set(({ knownModes }) => (
      knownModes.get(threadId) === mode ? {} : { knownModes: new Map(knownModes).set(threadId, mode) }
    )),
    rememberThreads: (threads) => set(({ knownModes }) => {
      const next = new Map(knownModes);
      for (const thread of threads) next.set(thread.remoteId, thread.accessMode);
      return { knownModes: next };
    }),
  }));
}

export type AgentAccessDraftStore = ReturnType<typeof createAgentAccessDraftStore>;
export const AgentAccessDraftContext = createContext<AgentAccessDraftStore | null>(null);

export function useAgentAccessDrafts(): AgentAccessDraftStore {
  const drafts = useContext(AgentAccessDraftContext);
  if (!drafts) throw new Error("AgentAccessDraftContext is missing.");
  return drafts;
}

export function ipcErrorMessage(error: unknown, fallback: string): string {
  return error instanceof Error
    ? error.message.replace(/^Error invoking remote method '[^']+': (?:Error: )?/, "").trim() || fallback
    : fallback;
}

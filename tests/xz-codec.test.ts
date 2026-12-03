import { describe, expect, it } from "vitest";
import { Bash } from "just-bash";

describe("XZ archive compatibility", () => {
  it("round trips a tar.xz archive through just-bash", async () => {
    const bash = new Bash();
    const result = await bash.exec("echo katarune > hello.txt; tar -cJf archive.tar.xz hello.txt && rm hello.txt && tar -xJf archive.tar.xz && cat hello.txt");
    expect(result.exitCode).toBe(0);
    expect(result.stdout).toBe("katarune\n");
  });
});

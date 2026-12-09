import { diagnostic } from "../diagnostics/logger";
import { OperationRejected } from "../diagnostics/operationRejected";
import { spawn } from "node:child_process";
import { existsSync } from "node:fs";
import { mkdtemp, writeFile, readFile, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join, dirname } from "node:path";
import type { RuntimeCharacterPackage } from "../../shared/characterPackages";
import { z } from "zod";

const validationReportSchema = z.object({ ok: z.boolean(), error: z.string().nullish() });

// Existing Players report exception text. Only forward exact, authored validation messages.
const publicValidationMessages = new Set([
  "动画必须是 VRMA 1.0。",
  "VRMA 没有有效的 Humanoid 骨骼。",
  "VRMA 人体骨骼映射无效。",
  "VRMA 没有有效的动画或正时长。",
  "VRMA 节点或场景无效。",
  "VRMA 节点层级无效。",
  "VRMA 节点变换无效。",
  "VRMA 轨道节点无效或重复。",
  "VRMA 人体缺少 Hips。",
  "VRMA 预设表情无效。",
  "VRMA 自定义表情名称无效。",
  "VRMA 视线原点无效。",
  "每个 VRMA 必须包含一段非空动画。",
  "VRMA 动画采样器无效。",
  "VRMA 动画数据引用无效。",
  "VRMA 动画采样数据无效。",
  "VRMA 动画时间无效。",
  "VRMA 动画包含无效数值。",
  "VRMA 动画旋转须为单位四元数。",
  "资源引用了外部 buffer。",
  "资源引用了外部图像。",
  "动画文件大小无效。",
  "动作需要 VRMA 或原生 .bundle；请先用 Unity 将 .anim 打包。",
  "舞蹈伴奏不能超过一小时。",
  "舞蹈伴奏短于动作。",
]);

export async function validateCharacterPackage(
  executable: string,
  pack: RuntimeCharacterPackage,
  signal: AbortSignal,
  convertedVrmPath?: string,
  onConverted?: () => void,
): Promise<void> {
  signal.throwIfAborted();
  const stage = await mkdtemp(join(tmpdir(), "katarune-package-validation-"));
  try {
    const input = join(stage, "package.json");
    const output = join(stage, "result.json");
    await writeFile(input, JSON.stringify(pack));
    const marker = join(stage, "conversion-complete");
    let conversionReported = false;
    const reportConversion = () => {
      if (conversionReported || signal.aborted || !onConverted || !existsSync(marker)) return;
      conversionReported = true;
      onConverted();
    };
    const progressTimer = onConverted && setInterval(reportConversion, 100);
    try {
      await new Promise<void>((resolve, reject) => {
        const child = spawn(
          executable,
          [
            "-batchmode",
            "-nographics",
            "--validate-package",
            input,
            "--validation-result",
            output,
            ...(convertedVrmPath ? ["--converted-vrm", convertedVrmPath] : []),
            "-nolog",
          ],
          {
            cwd: dirname(executable),
            windowsHide: true,
            stdio: "ignore",
            env: {
              ...process.env,
              KATARUNE_AVATAR_PIPE: "",
              KATARUNE_CHARACTER_PACKAGE: "",
            },
          },
        );
        let failure: Error | undefined;
        const abort = () => {
          failure =
            signal.reason instanceof Error
              ? signal.reason
              : new Error("验证已取消。");
          child.kill();
        };
        const timer = setTimeout(() => {
          failure = new Error("Unity 角色包验证超时。");
          child.kill();
        }, 120_000);
        signal.addEventListener("abort", abort, { once: true });
        child.once("error", (error) => {
          clearTimeout(timer);
          signal.removeEventListener("abort", abort);
          reject(error);
        });
        child.once("exit", () => {
          clearTimeout(timer);
          signal.removeEventListener("abort", abort);
          failure ? reject(failure) : resolve();
        });
        if (signal.aborted) abort();
      });
    } finally {
      if (progressTimer) clearInterval(progressTimer);
      reportConversion();
    }
    signal.throwIfAborted();
    const report = validationReportSchema.parse(JSON.parse(await readFile(output, "utf8")));
    if (!report.ok && convertedVrmPath && !existsSync(marker)) {
      throw new OperationRejected("invalid-input", "无法将此 VRM 0.x 模型转换为 VRM 1.0。请确认模型文件完整。");
    }
    if (!report.ok) {
      if (report.error === "动画包含不符合 VRMA 规范的轨道。") {
        throw new OperationRejected(
          "invalid-input",
          "VRMA 含有不受支持或重复的动画轨道，请检查骨骼映射后重新导出。",
        );
      }
      if (report.error && publicValidationMessages.has(report.error)) {
        throw new OperationRejected("invalid-input", report.error);
      }
      throw new Error(report.error || "Unity 角色包验证失败。");
    }
  } catch (error) {
    if (error instanceof OperationRejected) throw error;
    diagnostic(signal.aborted ? "info" : "error", signal.aborted ? "package.validation-cancelled" : "package.validation-failed", {}, signal.aborted ? undefined : error);
    throw error;
  } finally {
    await rm(stage, { recursive: true, force: true });
  }
}

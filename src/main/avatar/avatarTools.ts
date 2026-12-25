import { tool, type ToolSet } from "ai";
import { z } from "zod";
import { avatarControlSchema, avatarStepSchema, avatarPerformSchema, type AvatarPerformResult } from "../../shared/avatarPerformance";
import type { AvatarCapabilities } from "../../shared/avatar";

function describeAction(action: AvatarCapabilities["actions"][number]): string {
  const duration = action.durationSeconds;
  const timing =
    duration !== undefined && duration > 0
      ? `，约 ${Math.max(1, Math.round(duration))} 秒`
      : "";
  const layer = action.layer === "head" ? "，头部" : action.layer === "upperBody" ? "，上半身" : "，全身";
  return `${actionSelector(action)}（${action.label}${layer}${action.kind === "loop" ? "，持续姿态" : timing}）${action.description ? `：${action.description}` : ""}`;
}
function actionSelector(action: AvatarCapabilities["actions"][number]): string {
  return action.key ? `action:${action.key}` : action.id;
}

type AvatarToolContext = {
  capabilities: AvatarCapabilities;
  permitted: AvatarCapabilities["actions"];
  options: NonNullable<AvatarCapabilities["expressionOptions"]>;
  signal: AbortSignal;
  current(): void;
  requireEnabled(ids: (string | null)[]): void;
  ownsDance(id: string): boolean;
  ownsPerformance(id: string): boolean;
  request(operation: string, value: string, abort: AbortSignal, toolCallId: string, dance?: { actionId: string; action: string }): Promise<string>;
};

// The SDK sees a per-turn snapshot. Recheck live ownership before execution.
export function createAvatarTools({
  capabilities, permitted, options, signal, current, requireEnabled, ownsDance, ownsPerformance, request,
}: AvatarToolContext): ToolSet {
  const actions = permitted.filter(action => action.kind !== "performance");
  const dances = permitted.filter(action => action.kind === "performance");
  const expressions = options.map(item => item.key);
  if (options.length && capabilities.expressions.includes("neutral")) expressions.push("neutral");
  const expressionHelp = options.map(item => `${item.key}（${item.name}）：${item.description}`).concat(
    expressions.includes("neutral") ? ["neutral（恢复中性）"] : []).join("；");
  if (!permitted.length && !expressions.length) return {};
  const inputSchema = avatarPerformSchema.safeExtend({ steps: z.array(avatarStepSchema.extend({
    action: (actions.length ? z.enum(actions.map(actionSelector)).nullish() : z.null().optional())
      .describe("身体动作，只能选择本字段枚举中的动作名称；动作名称不代表同名面部表情。不需要动作时省略或填 null。"),
    expression: (expressions.length ? z.enum(expressions).nullish() : z.null().optional())
      .describe("面部表情，只能选择本字段枚举中的表情名称，不能照搬 action 的名称。动作不要求搭配表情；没有合适表情时省略或填 null，保持现有表情。"),
  })).min(1).max(32) }).superRefine(({ steps }, ctx) => {
    let previousAction: AvatarCapabilities["actions"][number] | undefined;
    steps.forEach((step, index) => {
      if (step.at === "after_action" && previousAction?.kind === "loop")
        ctx.addIssue({ code: "custom", path: ["steps", index, "at"], message: "不能等待持续姿态，请使用 sentence 或 end 触发。" });
      if (step.action) previousAction = actions.find(action => actionSelector(action) === step.action);
    });
  });
  const exampleAction = actions.find(action => action.kind !== "loop") ?? actions[0];
  const exampleExpression = expressions.includes("happy") ? "happy" : expressions[0];
  const example = { steps: [{ at: "start", ...(exampleAction ? { action: actionSelector(exampleAction) } : {}),
    ...(exampleExpression ? { expression: exampleExpression } : {}) }] };
  const calls = new Map<string, { operation: string; value: string; result: Promise<string> }>();
  const executeRequest = (operation: string, value: string, abort: AbortSignal, toolCallId: string, dance?: { actionId: string; action: string }) => {
    const prior = calls.get(toolCallId);
    if (prior) {
      if (prior.operation !== operation || prior.value !== value) throw new Error("重复工具调用的参数不一致。");
      return prior.result;
    }
    const result = request(operation, value, abort, toolCallId, dance);
    calls.set(toolCallId, { operation, value, result });
    return result;
  };
  return {
    ...(actions.length || expressions.length ? {
    avatar_perform: tool({
      description: `为接下来一段正文安排动作和表情，调用后正常输出对白。steps 是步骤列表，每步直接填 action 和/或 expression 名称，不填写 id、when 或内部节点引用。身体动作与面部表情是独立能力，动作存在不代表有同名表情；没有合适表情时省略 expression 或填 null，不必为每个动作搭配表情。调用示例：${JSON.stringify(example)}。at：start=对白开始；sentence=第 sentence 句开始（从1编号，按句末标点或换行分句）；after_action=列表中最近一个带动作的步骤正常完成后；end=对白结束。after_action 只能接在一次性动作后。相同触发条件并行，同身体通道的一次性动作排队。表情统一使用100%强度，不填写权重；表情保持到下次改变。无关字段可省略或填null。持续姿态在对白结束时播完当前循环再退出，一次性动作完整播完。未出现的句子和失败动作的后继步骤跳过。返回接收确认，实际播放由身体执行。可用动作：${actions.map(describeAction).join("；")}。可用表情：${expressionHelp}。`,
      inputSchema,
      execute: async (input, { toolCallId }): Promise<AvatarPerformResult> => {
        current();
        const resolved = { steps: inputSchema.parse(input).steps.map(step => ({ ...step,
          sentence: step.sentence ?? undefined,
          action: step.action ? actions.find(action => actionSelector(action) === step.action)!.id : null,
        })) };
        requireEnabled(resolved.steps.map(step => step.action));
        const performanceId = await executeRequest("performance", JSON.stringify(resolved), signal, toolCallId);
        current();
        return { status: "accepted", performanceId, steps: resolved.steps.map(step => ({
          action: step.action ? capabilities.actions.find(action => action.id === step.action)!.label : undefined,
          expression: step.expression ?? undefined,
        })) };
      },
    }),
    } : {}),
    avatar_control: tool({
      description: "控制本会话已接收的日常编排或完整演出。cancel 停止目标并释放占用；finish 仅支持日常编排的自然收尾，舞蹈不支持。使用 avatar_perform 或 avatar_play 返回的 performanceId。明确停止成功后，后续新正文恢复出声。",
      inputSchema: avatarControlSchema,
      execute: async ({ performanceId, command }, { toolCallId }) => {
        current();
        const dance = ownsDance(performanceId);
        if (dance) {
          if (command !== "cancel") throw new Error("舞蹈不支持 finish，请使用 cancel 停止演出。");
          await executeRequest("dance-cancel", performanceId, signal, toolCallId);
        } else {
          if (!ownsPerformance(performanceId)) throw new Error("该表演不属于当前角色会话或已经释放。");
          await executeRequest(`performance-${command}`, performanceId, signal, toolCallId);
        }
        return { status: "accepted" as const, performanceId, command };
      },
    }),
    ...(dances.length ? { avatar_play: tool({
      description: `安排一支完整舞蹈，只填写 action。需要引导语时先输出原生正文，再调用本工具；播放器会等待前文播完。返回 accepted 仅表示接收，实际启动与终态由播放器回报。接收后的正文和演出期间的新回复只进入聊天记录，不出声、不占用歌词、不在演后补播。演出期间不能再次安排舞蹈或日常动作；用户要求停止时调用 avatar_control.cancel。可用舞蹈：${dances.map(describeAction).join("；")}。`,
      inputSchema: z.object({ action: z.enum(dances.map(actionSelector)) }),
      execute: async ({ action }, { toolCallId }) => {
        current();
        signal.throwIfAborted();
        const dance = dances.find(dance => actionSelector(dance) === action);
        if (!dance) throw new Error("当前角色未授权该演出。");
        requireEnabled([dance.id]);
        const performanceId = await executeRequest("dance", dance.id, new AbortController().signal, toolCallId, { actionId: dance.id, action: dance.label });
        current();
        return { status: "accepted" as const, performanceId, action: dance.label };
      },
    }) } : {}),
  };
}

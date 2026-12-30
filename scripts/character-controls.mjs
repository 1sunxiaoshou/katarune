import { closeSync, fstatSync, openSync, readSync } from "node:fs";
import { isDeepStrictEqual } from "node:util";

// Unity writes clip settings after the curve payload. Some source clips exceed 150 MB.
export function clipTiming(path) {
  const file = openSync(path, "r");
  try {
    const size = fstatSync(file).size;
    let length = Math.min(size, 16384);
    for (;;) {
      const tail = Buffer.alloc(length);
      readSync(file, tail, 0, length, size - length);
      const settings = tail.toString("utf8");
      const stop = settings.match(/^\s*m_StopTime:\s*(\S+)/m);
      const start = settings.match(/^\s*m_StartTime:\s*(\S+)/m);
      if (stop && start) {
        const duration = +stop[1] - +start[1];
        if (!Number.isFinite(duration) || duration < 0 || +start[1] !== 0) break;
        return { duration, loop: /^\s*m_LoopTime:\s*1\s*$/m.test(settings) };
      }
      if (length >= Math.min(size, 4194304)) break;
      length = Math.min(size, length * 2);
    }
    throw new Error(`无法读取动画时间轴 ${path}`);
  } finally {
    closeSync(file);
  }
}

export function parameters(source) {
  const { m_DefaultValues: defaults, m_Values } = source.controller;
  const arrays = { 1: "m_FloatValues", 3: "m_IntValues", 4: "m_BoolValues", 9: "m_BoolValues" };
  return new Map(m_Values.m_ValueArray.map(({ m_ID, m_Type, m_Index }) =>
    [source.tos[m_ID], { type: m_Type, value: defaults[arrays[m_Type]]?.[m_Index] }]));
}

export function stateClip(source, state, set = 0) {
  const index = state.m_BlendTreeConstantIndexArray?.[set] ?? (set === 0 ? 0 : -1);
  const nodes = state.m_BlendTreeConstantArray?.[index]?.m_NodeArray;
  if (index === -1) return;
  if (!nodes?.length) {
    if (!state.m_BlendTreeConstantIndexArray?.length && !state.m_BlendTreeConstantArray?.length) return;
    throw new Error(`控制器运动索引未解析 ${source.name}/${source.tos[state.m_NameID]} [${index}]`);
  }
  if (nodes.length !== 1) throw new Error(`尚不支持多片段混合树 ${source.name}/${source.tos[state.m_NameID]}`);
  const clip = source.clips[nodes[0].m_ClipID];
  if (!clip || clip.index !== nodes[0].m_ClipID || !clip.name)
    throw new Error(`控制器片段未解析 ${source.name}/${source.tos[state.m_NameID]}`);
  return clip;
}

function transitionSeconds(edge, length) {
  if (!edge) return 0;
  return edge.m_TransitionDuration * (edge.m_HasFixedDuration ? 1 : length);
}

// Resolve the actual motion-set references, including the synchronized accessory
// layer. The display controller can use the same state names with different edges.
const npcStems = {
  greet: "Greet01", nod: "Nod01", "shake-head": "ShakeHead01", "talk-gesture": "Talk03",
  clap: "Clap01", encourage: "Encourage01", talk: "Chat01", think: "Think01", cheer: "Cheer01",
  confused: "Confuse01", shrug: "Shrug01", point: "PointF01", akimbo: "Akimbo01",
  "hold-arms": "HoldArm01", afraid: "Afraid01", downcast: "Downcast01", alert: "Alert01",
  read: "PersonalRead01", whisper: "Whisper01", "point-left": "PointL01", "point-right": "PointR01",
};

export function interactionTimings(source, model, actions) {
  if (!["NPC_" + model, "NPC_" + model + "_Edit"].includes(source.name))
    throw new Error("NPC 控制器与人物不匹配 " + model);
  const { controller, tos } = source;
  const layer = name => controller.m_LayerArray.find(l => tos[l.m_Binding] === name);
  const base = layer("Base Layer"), sync = layer("StreamerSyncLayer");
  const result = {};
  for (const { key, playback } of actions) {
    const stem = npcStems[key], head = playback.layer === "head";
    const owner = head ? layer("HeadAnimLayer") : base;
    const machine = controller.m_StateMachineArray[owner.m_StateMachineIndex];
    const states = machine.m_StateConstantArray;
    const unique = (items, label) => {
      if (items.length !== 1) throw new Error(`NPC 互动动作 ${key} 的${label}匹配到 ${items.length} 项`);
      return items[0];
    };
    const state = suffix => {
      const name = "Ani_Avatar_NPC_" + model.slice(7) + "_" + stem + suffix;
      const binding = head ? owner : sync;
      if (binding?.m_StateMachineIndex !== owner.m_StateMachineIndex) throw new Error("缺少同步动画层 " + key);
      const index = unique(source.clips.filter(c => c.name === name), name).index;
      const s = unique(states.filter(s => {
        const tree = s.m_BlendTreeConstantArray[s.m_BlendTreeConstantIndexArray[binding.m_StateMachineMotionSetIndex]];
        return tree?.m_NodeArray.length === 1 && tree.m_NodeArray[0].m_ClipID === index;
      }), "动画状态");
      if (s.m_Speed !== 1 || s.m_SpeedParamID || (!head &&
          stateClip(source, s, base.m_StateMachineMotionSetIndex).name !== "Ani_Avatar_NPC_" + model.split("_")[1] + "_" + stem + suffix))
        throw new Error("NPC 身体与辅骨动作或速度不匹配 " + key);
      return s;
    };
    const edge = (edges, target, timed, trigger) => {
      const e = unique(edges.filter(e => states[e.m_DestinationState] === target), "过渡");
      if (!e.m_HasFixedDuration || e.m_HasExitTime !== timed || e.m_AutoTransitionOffset ||
          (timed && e.m_ConditionConstantArray.length) ||
          (trigger && !e.m_ConditionConstantArray.some(c => tos[c.m_EventID] === trigger && c.m_ConditionMode === 1)))
        throw new Error("未支持的 NPC 过渡 " + tos[e.m_ID]);
      return e;
    };
    const loop = playback.kind === "loop";
    const first = state(loop ? "BS" : ""), last = loop ? state("AS") : first;
    const start = edge(machine.m_AnyStateTransitionConstantArray, first, false, head ? "HeadFreeStyle" : "FreeStyle");
    if (start.m_TransitionOffset) throw new Error("不支持非零的互动起始偏移 " + key);
    const timing = { startBlend: start.m_TransitionDuration, returnAt: 1, returnBlend: start.m_TransitionDuration };
    if (!head) {
      const standby = unique(last.m_TransitionConstantArray.map(e => states[e.m_DestinationState])
        .filter(s => s && tos[s.m_NameID] === "Standby"), "待机状态");
      const back = edge(last.m_TransitionConstantArray, standby, true);
      if (back.m_TransitionOffset) throw new Error("不支持非零的待机偏移 " + key);
      timing.returnAt = back.m_ExitTime;
      timing.returnBlend = back.m_TransitionDuration;
    }
    if (loop) {
      const main = state("Loop");
      const enter = edge(first.m_TransitionConstantArray, main, true);
      const exit = edge(main.m_TransitionConstantArray, last, false, "FreeStateTrigger");
      Object.assign(timing, { loopAt: enter.m_ExitTime, loopBlend: enter.m_TransitionDuration,
        loopOffset: enter.m_TransitionOffset, exitBlend: exit.m_TransitionDuration, exitOffset: exit.m_TransitionOffset });
    }
    result[key] = timing;
  }
  return result;
}

// New profiles need only the source model name and a human-readable name.
// Discover the display slots by the actual ShowCharacter edges, not file names.
export function displaySlots(source) {
  const states = source.controller.m_StateMachineArray[0].m_StateConstantArray;
  const find = name => states.find(s => source.tos[s.m_NameID] === name);
  const show = find("ShowCharacter");
  if (!show) throw new Error("缺少 ShowCharacter 状态");
  const slots = new Set();
  for (const edge of show.m_TransitionConstantArray) {
    for (const c of edge.m_ConditionConstantArray) {
      if (c.m_ConditionMode !== 1) continue;
      const match = /^Show([1-9]\d*)$/.exec(source.tos[c.m_EventID]);
      if (match) slots.add("show-" + match[1].padStart(2, "0"));
    }
  }
  if (find("TeamConfig_BS")) slots.add("entrance");
  if (!slots.size) throw new Error("角色控制器没有可识别的展示动作");
  return [...slots].sort((a, b) => a === "entrance" ? 1 : b === "entrance" ? -1 : a.localeCompare(b));
}

export function displayActions(source, spec, timing) {
  const { tos, controller } = source;
  const machine = controller.m_StateMachineArray[0];
  const states = machine.m_StateConstantArray;
  const find = name => states.findIndex(s => tos[s.m_NameID] === name);
  const standby = find("ShowCharacter");
  if (standby < 0) throw new Error("缺少 ShowCharacter 状态");
  const loops = spec.entranceCycles ?? 1;
  if (!Number.isInteger(loops) || loops < 1 || loops > 32) throw new Error("编队循环次数须在 1 到 32 之间");
  return spec.actions.map(({ key }) => {
    const show = /^show-(\d+)$/.exec(key);
    const entry = show ? states[standby].m_TransitionConstantArray.find(edge =>
      edge.m_ConditionConstantArray.some(c => tos[c.m_EventID] === "Show" + Number(show[1]) && c.m_ConditionMode === 1)) : null;
    let index = key === spec.entrance ? find("TeamConfig_BS") : entry?.m_DestinationState;
    const phases = [], visited = new Set();
    let time = 0, blend = 0;
    while (index !== standby) {
      if (visited.has(index) || !states[index]) throw new Error(`无法确定 ${key} 的控制器路径，状态 ${index}`);
      visited.add(index);
      const state = states[index], name = tos[state.m_NameID], clip = stateClip(source, state);
      const prefix = "Ani_" + spec.modelName + "_";
      if (!clip?.name.startsWith(prefix) || state.m_Speed !== 1 || !Number.isInteger(state.m_CycleOffset))
        throw new Error(`展示动作需要核查 ${name}/${clip?.name}`);
      const section = clip.name.slice(prefix.length);
      const { duration } = timing(clip);
      if (!(duration > 0)) throw new Error("展示动作为空 " + section);
      // The desktop entrance requests an exit after N cycles. TabID is a game UI input.
      const teamLoop = name === "TeamConfig_Loop";
      const next = state.m_TransitionConstantArray.find(t => teamLoop ?
        t.m_ConditionConstantArray.some(c => tos[c.m_EventID] === "TabID" &&
          c.m_ConditionMode === 7 && c.m_EventThreshold === 9) :
        t.m_HasExitTime && !t.m_ConditionConstantArray.length);
      if (!next || next.m_TransitionOffset) throw new Error("未解析展示状态转换 " + name);
      const end = next.m_DestinationState === standby;
      const cycles = teamLoop ? loops : end ? 1 : next.m_ExitTime;
      if (!(cycles > 0 && cycles <= 32)) throw new Error("无效的展示状态时长 " + name);
      for (let i = 0; i < Math.ceil(cycles); i++) {
        const length = duration * Math.min(1, cycles - i);
        phases.push({ name, section, index, clip: clip.index, start: time, length, duration, cycle: i,
          blend: i ? 0 : blend, exitTime: next.m_HasExitTime ? next.m_ExitTime : null,
          transition: transitionSeconds(next, duration), desktopExit: teamLoop });
        time += length;
      }
      blend = transitionSeconds(next, duration);
      index = next.m_DestinationState;
    }
    return { key, phases, duration: time, trigger: entry && tos[entry.m_FullPathID] };
  });
}

export function eventTimeline(tables, actions, byGroup) {
  const events = [];
  for (const table of tables) {
    for (const group of table.groups) {
      const match = /^Manekin_.+?_Show(\d+)(?:_(.+))?$/.exec(group.label);
      const team = /^TeamConfig_(?:(BS|AS)_)?/.exec(group.label);
      const expression = /^Emo_Avatar_.+?_(TeamConfig|Show)_(\d+)(BS|Loop|AS)?(?:_([A-Z]))?$/.exec(group.label);
      const hits = [];
      for (const action of actions) {
        for (const phase of action.phases) {
          if (byGroup) {
            if (byGroup.get(group.label)?.includes(phase.name)) hits.push({ action, phase });
            continue;
          }
          if (expression) {
            const [, kind, number, part, variant] = expression;
            const section = [kind, number, part].filter(Boolean).join("_");
            // The suffix identifies an asset variant, not a cycle number.
            // Only a declared animatorStates route can select such a group.
            if (!variant && phase.section === section)
              hits.push({ action, phase });
            continue;
          }
          const key = match && "show-" + match[1].padStart(2, "0");
          const suffix = match?.[2] || "BS";
          if (team ? phase.name === "TeamConfig_" + (team[1] ?? "Loop") :
            key === action.key && (suffix === "Combo" ? phase.section.includes("_Combo_") :
            ["BS", "ManekinEff"].includes(suffix) ? phase === action.phases[0] :
            phase.name.endsWith("_" + suffix))) hits.push({ action, phase });
        }
      }
      if (!hits.length && group.events.length && !expression) throw new Error("事件组未对应动作 " + group.label);
      for (const e of group.events) {
        if (!Number.isFinite(e.value) || e.value < 0 || e.value > 1)
          throw new Error("事件时间不在片段范围内 " + group.label);
        // Keep the source order and offsets for review. Only the evaluation copy is sorted.
        events.push({ ...e, label: group.label, source: table.sha256,
          occurrences: hits.map(({ action, phase }) => ({
            action: action.key, section: phase.section, cycle: phase.cycle,
            time: phase.start + phase.duration * e.value,
          })) });
      }
    }
  }
  return events;
}

export function forAction(events, action) {
  return events.flatMap((event, index) => event.occurrences.filter(o => o.action === action)
    .map(o => ({ ...event, ...o, index }))).sort((a, b) => a.time - b.time ||
      (a.section !== b.section || a.cycle !== b.cycle ? b.value - a.value : 0));
}

// The manager slot points to one specific renderer/shape in the selected prefab.
// The sequence's property number can be zero or refer to another namespace.
export function expressionPlan(events, actions, data) {
  const clips = new Map(data.clips.map(clip => [clip.name, clip]));
  const slots = data.manager.slots;
  const phases = new Map(), sources = [];
  if (data.version !== 1 || clips.size !== data.clips.length || slots.some((s, i) => s.slot !== i))
    throw new Error("表情片段或槽位索引无效");
  const resolved = new Map();
  for (const clip of data.clips) {
    const shapes = [], components = [];
    const used = new Set();
    for (const track of clip.sections.flatMap(s => s.tracks)) {
      const target = slots[track.slot];
      if (!target || used.has(track.slot) || !track.keys.length) throw new Error("表情通道不完整 " + clip.name);
      used.add(track.slot);
      if (!target.shape) {
        components.push(track.slot);
        continue;
      }
      shapes.push({ renderer: target.renderer, shape: target.shape, keys: track.keys });
    }
    if (new Set(shapes.map(s => s.shape)).size !== shapes.length) throw new Error("表情目标重名 " + clip.name);
    resolved.set(clip.name, shapes);
    sources.push({ name: clip.name, cab: clip.cab, pathID: clip.pathID, sha256: clip.sha256,
      seconds: clip.sections.map(s => s.duration), shapes: shapes.length, componentSlots: components,
      keys: shapes.reduce((sum, t) => sum + t.keys.length, 0), extraRecords: clip.extra.count });
  }
  for (const event of events.filter(e => e.kind === 35)) {
    const name = event.strings[0]?.split("/").at(-1);
    const shapes = resolved.get(name);
    if (!shapes?.length || !event.occurrences.length || event.strings.length !== 1 || event.floats.join() !== "1,0") continue;
    if (event.value === 1 && event.flags.join() === "0,0,1" && name === "Cs_Emo_Avatar_Common_Attack_Normal") {
      // The native layer releases its shapes on exit. Check the referenced
      // reset pose, never append the reset clip to the end of the body action.
      if (shapes.every(t => t.keys.at(-1)[1] === (t.shape.endsWith("_Default") ? 100 : 0)))
        event.handling = "release-to-neutral";
      continue;
    }
    if (event.value !== 0 || event.flags.join() !== "0,1,0") continue;
    for (const hit of event.occurrences) {
      const phase = actions.find(a => a.key === hit.action)?.phases.find(p =>
        p.section === hit.section && p.cycle === hit.cycle && p.start === hit.time);
      if (!phase || phases.has(phase)) throw new Error("表情目标阶段不唯一 " + name);
      phases.set(phase, { name, shapes });
    }
    event.handling = "expression-shapes";
  }
  checkExpressionEndpoints(events, actions, clips, phases, resolved);
  return { phases, sources };
}

// Some tables carry a second pair of exit records with a distinct mode.
// Verify only the pose at normal completion. Their interruption behaviour
// and non-shape channels are not implied by that pose.
function checkExpressionEndpoints(events, actions, clips, phases, resolved) {
  for (const start of events.filter(e => e.handling === "expression-shapes")) {
    if (!start.source || !start.label) continue;
    const group = events.filter(e => e.kind === 35 && e.source === start.source && e.label === start.label);
    const [first, reset, end, normal] = group;
    if (group.length !== 4 || first !== start || reset.handling !== "release-to-neutral" ||
        ![end, normal].every(e => e.value === 1 && e.flags.join() === "0,0,3" &&
          isDeepStrictEqual(e.occurrences, reset.occurrences)) ||
        ![start, reset].every((e, i) => ["strings", "floats", "tail", "ss2", "yy"]
          .every(key => isDeepStrictEqual(e[key], group[i + 2][key])))) continue;
    const name = start.strings[0].split("/").at(-1);
    const shapes = resolved.get(name), neutral = resolved.get(reset.strings[0].split("/").at(-1));
    if (!shapes.length || shapes.length !== neutral.length || !shapes.every(s =>
      neutral.some(n => n.shape === s.shape && n.renderer === s.renderer && s.keys.at(-1)[1] === n.keys.at(-1)[1]))) continue;
    const lastKey = Math.max(...shapes.map(s => s.keys.at(-1)[0]));
    if (end.occurrences.length !== start.occurrences.length || !end.occurrences.every(hit => {
      const phase = actions.find(a => a.key === hit.action)?.phases.find(p =>
        p.section === hit.section && p.cycle === hit.cycle && p.start + p.length === hit.time);
      return phase && phases.get(phase)?.name === name && lastKey <= phase.length &&
        clips.get(name).sections.every(s => s.duration === phase.length);
    })) continue;
    for (const event of [end, normal]) {
      event.handling = "neutral-endpoint";
      event.evidence = { scope: "normal-end-shapes", start: start.offset, reset: reset.offset, lastKey,
        shapes: shapes.length, unknown: ["exit-mode-3", "component-tracks"] };
    }
  }
}

export function matches(condition, source, values) {
  const value = values.get(source.tos[condition.m_EventID]);
  if (value == null) return false;
  const n = condition.m_EventThreshold;
  switch (condition.m_ConditionMode) {
    case 1: return !!value;
    case 2: return !value;
    case 3: return value > n;
    case 4: return value < n;
    case 6: return value === n;
    case 7: return value !== n;
    default: throw new Error("未知的 Animator 条件 " + condition.m_ConditionMode);
  }
}

// Evaluate only controller inputs backed by serialized events. Every layer sees the
// same trigger on a tick. No fallback to matching an animation name by substring.
export function runLayer(source, layer, start, end, inputs, resolveClip, issue) {
  const machine = source.controller.m_StateMachineArray[layer.m_StateMachineIndex];
  const states = machine.m_StateConstantArray;
  if (!states.length) return [];
  const params = parameters(source);
  const values = new Map([...params].map(([name, p]) => [name, p.value]));
  const timeline = [];
  let current;
  function enter(index, time, edge) {
    const state = states[index];
    if (!state || edge?.m_TransitionOffset) throw new Error(`未支持的状态转换 ${source.name}/${index}`);
    const clip = stateClip(source, state, layer.m_StateMachineMotionSetIndex);
    const info = clip ? resolveClip(clip) : null;
    const speed = state.m_Speed * (values.get(source.tos[state.m_SpeedParamID]) ?? 1);
    const length = speed > 0 && info ? info.duration / speed : 0;
    if (current && current.time === time) timeline.pop();
    current = { index, name: source.tos[state.m_NameID], time, length, clip: info,
      speed, loop: state.m_Loop, emptySourceState: !clip, blend: transitionSeconds(edge, current?.length || 0) };
    timeline.push(current);
    if (timeline.length > 256) throw new Error("状态机存在循环 " + source.name);
  }
  enter(machine.m_DefaultState, start);
  const changes = new Map();
  for (const input of inputs) {
    const time = Math.max(start, input.time);
    if (!changes.has(time)) changes.set(time, []);
    changes.get(time).push(input);
  }
  if (!changes.has(end)) changes.set(end, []);
  const conditions = edge => edge.m_ConditionConstantArray.every(c => matches(c, source, values));
  for (const [time, group] of [...changes].sort(([a], [b]) => a - b)) {
    if (time > end) break;
    let guard = 0;
    for (;;) {
      const state = states[current.index];
      const edge = state.m_TransitionConstantArray.find(e => e.m_HasExitTime && conditions(e));
      if (!edge || !(current.length > 0)) break;
      const at = current.time + current.length * edge.m_ExitTime;
      if (at > time || at >= end - 1e-5) break;
      if (++guard > 128) throw new Error("自动转换循环 " + source.name);
      enter(edge.m_DestinationState, at, edge);
    }
    if (time >= end - 1e-5 || !group.length) continue;
    for (const event of group) {
      if (!params.has(event.parameter)) continue;
      values.set(event.parameter, event.value);
    }
    const next = [...machine.m_AnyStateTransitionConstantArray, ...states[current.index].m_TransitionConstantArray]
      .find(e => (e.m_CanTransitionToSelf || e.m_DestinationState !== current.index) &&
        (!e.m_HasExitTime || time >= current.time + current.length * e.m_ExitTime) && conditions(e));
    if (next) enter(next.m_DestinationState, time, next);
    // Empty source states (motion index -1) are valid. A sibling layer may
    // have an active clip while this layer only consumes its transitions.
    for (const event of group) if (params.get(event.parameter)?.type === 9) values.set(event.parameter, false);
  }
  return timeline;
}

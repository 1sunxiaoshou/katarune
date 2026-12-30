import { existsSync, readFileSync, readdirSync } from "node:fs";
import { basename, join, relative } from "node:path";
import { crc32 } from "node:zlib";
import { attachmentWindow, bindInitialPreset, displayInputs, verifyGate } from "./character-state.mjs";
import { bindDisplayOptions, bindRendererDefaults, checkIKReference, checkPresets, displayComponents, effectReceiver, missingParameter, traceDisplayEvents, traceEffectEvents } from "./character-bindings.mjs";
import { clipTiming, displayActions, eventTimeline, expressionPlan, forAction, parameters, runLayer, stateClip } from "./character-controls.mjs";

export const json = path => JSON.parse(readFileSync(path, "utf8").replace(/^\uFEFF/, ""));
const optional = (path, fallback) => existsSync(path) ? json(path) : fallback;
function localName(name) {
  if (!name || name !== basename(name) || name.includes("..") || /[\\/:]/.test(name))
    throw new Error("不安全的文件名 " + name);
  return name;
}

function anchorLookup(root, control) {
  const bones = [...Object.values(json(join(root, "OriginalAvatar.json")).m_TOS), ...Object.values(control.paths ?? {})];
  const hashes = new Set(control.display.controller.m_LayerArray.flatMap(l =>
    l.m_SkeletonMask.m_Data.map(item => item.m_PathHash)));
  const anchors = control.bindings.flatMap(item => item.anchors ?? []);
  return slot => {
    if (!slot) return;
    const alias = anchors.filter(a => a.slot === slot && a.path).map(a => a.path);
    const direct = bones.filter(path => path === slot || path.endsWith("/" + slot));
    for (const path of [slot, "Root/" + slot]) if (hashes.has(crc32(path))) direct.push(path);
    const choices = new Set(alias.length ? alias : direct);
    if (choices.size !== 1) throw new Error(`展示挂点 ${slot} 匹配到 ${choices.size} 个目标`);
    return [...choices][0];
  };
}

function materials(dir, base, report) {
  const folder = join(dir, "ToonSource");
  if (!existsSync(folder)) return;
  for (const file of readdirSync(folder).filter(f => f.endsWith(".json"))) {
    const path = join(folder, file), mat = json(path);
    if (!mat.Name || !mat.tex) continue;
    if (!mat.shader?.name || !Array.isArray(mat.keywords) || !Array.isArray(mat.disabledShaderPasses))
      throw new Error("材质头不完整 " + file);
    report.materials.push({ file: relative(base, path), name: mat.Name, shader: mat.shader.name,
      keywords: mat.keywords, disabled: mat.disabledShaderPasses, queue: mat.queue, instancingFlags: mat.instancingFlags,
      lightmapFlags: mat.lightmapFlags, tags: mat.stringTagMap, textureSlotTailRaw: mat.textureSlotTailRaw });
  }
}

function bindClip(dir, ctrl, bindings, clip) {
  const matches = bindings.filter(v => v.ownerPathID === ctrl.ownerPathID && v.index === clip.index &&
    v.pathID === clip.pathID && v.cab.toLowerCase() === clip.cab.toLowerCase());
  if (matches.length !== 1 || matches[0].name !== clip.name)
    throw new Error(`动画引用不唯一 ${ctrl.name}/${clip.name} (${clip.pathID})`);
  const file = join(dir, "Animations", localName(matches[0].file));
  return { file, name: clip.name, id: clip.pathID, ...clipTiming(file) };
}

function requests(events, name) {
  const hits = [];
  for (const e of events) {
    if (e.kind === 0 && e.strings[0] === name) hits.push({ time: e.time, onExit: e.value === 1 && e.flags[2] === 1 });
    if (e.kind !== 60 || !e.strings.includes(name)) continue;
    const index = e.strings.indexOf(name), [count, ...weights] = e.floats;
    const sum = list => list.reduce((a, b) => a + b, 0);
    if (count !== weights.length || weights.some(w => !(w > 0)) || index >= count ||
        Math.abs(sum(weights) - 1) > 1e-5) throw new Error("无法确定候选权重 " + name);
    hits.push({ time: e.time, choiceGroup: e.index + 1, choiceStart: sum(weights.slice(0, index)),
      choiceEnd: index + 1 === count ? 1 : sum(weights.slice(0, index + 1)) });
  }
  return hits;
}

function addTracks(fx, detail, dir, ctrl, bindings, action, start, end, signals, issue, variants) {
  const params = parameters(ctrl);
  const inputs = signals.filter(e => params.has(e.strings[0])).map(e => {
    const parameter = e.strings[0], type = params.get(parameter).type;
    const value = type === 9 ? true : type === 4 ? !!e.floats[1] : e.floats[1];
    e.handled = true;
    return { parameter, value, time: e.time };
  });
  for (const [i, layer] of ctrl.controller.m_LayerArray.entries()) {
    if (i && !layer.m_DefaultWeight) continue;
    const name = ctrl.tos[layer.m_Binding];
    const variant = variants.find(v => v.gate.controller === ctrl.name && v.gate.layer === name);
    if (!variant) sample(layer, name, inputs);
    else for (const enabled of [false, true]) {
      const { gate, option, event } = variant;
      const signal = { parameter: gate.parameter, value: gate.value, time: event.time };
      const selection = { optionKey: option.key, optionValue: String(enabled === option.binding.active) };
      const states = sample(layer, name, enabled ? [...inputs, signal] : inputs, selection);
      if (states.length !== 1 || states[0].clip?.id !== (enabled ? gate.to : gate.from).clip?.pathID)
        throw new Error("选项未唯一绑定原始动画 " + option.key);
      option.bound = true;
    }
  }
  function sample(layer, name, inputs, selection) {
    const states = runLayer(ctrl, layer, start, end, inputs, c => bindClip(dir, ctrl, bindings, c), issue);
    detail.controllers.push({ action, controller: ctrl.name, owner: ctrl.ownerPath, name, inputs, ...selection,
      states: states.map(s => ({ ...s, clip: s.clip?.name, pathID: s.clip?.id })) });
    for (const [n, s] of states.entries()) {
      if (!s.clip) continue;
      if (s.speed !== 1) throw new Error(`需要换算特效播放速度 ${s.clip.name} × ${s.speed}`);
      const stop = states[n + 1]?.time ?? end;
      const length = stop - s.time;
      if (length < 1e-5) continue;
      const prev = states[n - 1];
      const blend = prev?.clip && prev.length && s.blend > 0 ? s.blend : 0;
      // A zero-length state can hold active/renderer/material values. A loop
      // reuses a single sampling period, independent of its state lifetime.
      fx.layers.push({ action, ...selection, start: s.time, emitDuration: length, fadeOutMaxSeconds: 0, clip: s.clip.file,
        period: (s.loop || s.clip.loop) && s.length > 0 && s.length < length - 1e-5 ? s.length : undefined,
        clipRoot: ctrl.ownerPath || undefined, continueParticles: !!blend,
        transformBlendInSeconds: blend ? Math.min(blend, length) : undefined });
    }
    return states;
  }
}

function repeatedStreams(nodes, parent = "") {
  return nodes.flatMap(node => {
    const path = parent ? parent + "/" + node.name : node.name;
    const source = node.particleRenderer?.vertexStreams ?? [];
    const layout = [...new Set(source)];
    const here = layout.length === source.length ? [] : [{ path, source, layout }];
    return here.concat(repeatedStreams(node.children ?? [], path));
  });
}

function buildEffect(ctx, name) {
  const { spec, root, report, resolve, issue } = ctx;
  const dir = join(root, "Effects", localName(name)), file = join(dir, "effect.json");
  const doc = json(file);
  if (doc.name !== name || doc.nodes.length !== 1 || doc.source?.isQuest) throw new Error("展示特效来源错误 " + name);
  const meta = optional(join(dir, "prop.meta.json"), { renderers: [] });
  const fbx = join(dir, name + ".fbx");
  const controllers = optional(join(dir, "Controllers.json"), []);
  const bindings = optional(join(dir, "Animations", "ClipBindings.json"), []);
  const anchors = [...new Set((doc.followAnchors ?? []).map(a => a.name).filter(Boolean))];
  if (anchors.length > 1) throw new Error("存在多个跟随目标 " + name);
  const choice = spec.effects?.[name];
  const attachBone = resolve(anchors[0]);
  const fx = { name, effectJson: file, toonSource: join(dir, "ToonSource"), resetRootPosition: true,
    attachBone, meshPivotSpace: choice?.meshPivotSpace, segments: [], layers: [] };
  const detail = { name, source: doc.source, summary: doc.summary, anchors, attachBone, controllers: [],
    selection: choice?.selection, meshPivotSpace: choice?.meshPivotSpace, pinned: !!choice?.source };
  if (new Set(doc.source.candidates?.map(c => [c.nodeCount, c.meshRenderers, c.particleSystems].join("/"))).size > 1 &&
      !choice?.source) issue("存在结构不同的同名特效 " + name);
  detail.repeatedStreams = repeatedStreams(doc.nodes);
  report.effects.push(detail);
  const receiver = effectReceiver(ctx.bindings, detail, controllers);
  if (choice?.source && (choice.source.pathID !== doc.source.pathID || choice.source.cab !== doc.source.cab))
    throw new Error("提取结果与选定的来源不一致 " + name);
  const { particleSystems, particleSystemsExact, particleRenderersExact, particleMeshes, particleMeshesVerified } = doc.summary;
  if (particleSystems !== particleSystemsExact || particleSystems !== particleRenderersExact ||
      particleMeshes !== particleMeshesVerified) throw new Error("特效完整性校验失败 " + name);
  materials(dir, root, report);
  if (meta.renderers.length) {
    if (!existsSync(fbx)) throw new Error("特效模型缺失 " + name);
    fx.model = fbx;
    fx.includeSkins = meta.renderers.some(r => r.skinned);
    fx.excludeRenderers = meta.renderers.filter(r => /_LOD[1-9]\d*$/i.test(r.name) &&
      meta.renderers.some(a => a.name === r.name.replace(/_LOD\d+$/i, ""))).map(r => r.name);
    fx.disabledRenderers = meta.renderers.filter(r => !r.enabled).map(r => r.name);
  }
  for (const action of report.actions) {
    const events = forAction(report.events, action.key);
    const calls = requests(events, name);
    if (!calls.length) continue;
    const { time: start, ...options } = calls[0];
    const interval = attachmentWindow(ctx.inputs, action, events, name);
    const end = interval?.end ?? action.duration;
    if (interval) (detail.attachmentWindows ??= []).push(interval);
    if (start >= end - 1e-5) {
      if (!options.onExit || controllers.length || meta.renderers.length)
        throw new Error("离场事件没有可用的粒子生命周期 " + name);
      const systems = [];
      function visit(node) {
        if (node.particleSystem) systems.push(node.particleSystem);
        for (const child of node.children ?? []) visit(child);
      }
      visit(doc.nodes[0]);
      const max = curve => Math.max(curve.constant ?? 0, curve.constantMin ?? 0, curve.constantMax ?? 0);
      const emitDuration = Math.max(...systems.map(ps => max(ps.startDelay) + ps.duration));
      const fadeOutMaxSeconds = Math.max(...systems.map(ps => max(ps.startLifetime)));
      if (!(emitDuration > 0 && fadeOutMaxSeconds > 0)) throw new Error("未解析离场时间 " + name);
      fx.segments.push({ action: action.key, start, ...options, emitDuration, fadeOutMaxSeconds });
      continue;
    }
    fx.segments.push({ action: action.key, start, emitDuration: end - start, fadeOutMaxSeconds: 0, ...options });
    const signals = events.filter(e => e.kind === 41 && e.strings[1] === name);
    const variants = [];
    traceEffectEvents(report, detail, controllers, events, calls);
    if (ctx.inputs && receiver) for (const e of events.filter(t => t.kind === 75 && t.strings[1] === name)) {
      const record = report.events[e.index], gate = record.evidence;
      const proof = gate && verifyGate(ctx.inputs, gate);
      if (!proof) continue;
      const unlocked = spec.openStates?.[gate.gate];
      const option = ctx.options.find(o => o.binding.gate === gate.gate);
      if (option) {
        if (unlocked !== undefined) throw new Error("同一条件不能同时设为固定值和选项 " + gate.gate);
        variants.push({ option, gate, event: e });
        record.evidence = { ...gate, proof, option: option.key, unknown: [] };
        record.handling = "option-layer";
        continue;
      }
      if (unlocked !== undefined && typeof unlocked !== "boolean") throw new Error("无效开放状态 " + gate.gate);
      record.evidence = { ...gate, proof, unlocked: unlocked ?? null, unknown: unlocked === undefined ? ["account-state"] : [] };
      if (unlocked === true) signals.push(e);
      else record.handling = unlocked === false ? "gate-closed" : "external-state";
    }
    for (const ctrl of controllers)
      addTracks(fx, detail, dir, ctrl, bindings, action.key, start, end, signals, issue, variants);
    const playback = ctx.control.legacy.filter(p => p.name === name && p.rootID === doc.source.pathID &&
      p.sourceCab.toLowerCase() === doc.source.cab.toLowerCase());
    if (!playback.length && bindings.some(b => b.component === "Animation"))
      throw new Error("未确认的旧版动画引用 " + name);
    for (const component of playback) {
      if (!component.enabled || !component.playAutomatically || component.defaultID === "0") continue;
      const clip = bindings.find(b => b.component === "Animation" && b.ownerPathID === component.ownerPathID &&
        b.pathID === component.defaultID && b.cab.toLowerCase() === component.defaultCab.toLowerCase());
      if (!clip) throw new Error("找不到旧版默认动画 " + name + "/" + component.defaultID);
      detail.controllers.push({ action: action.key, legacy: component, clip: clip.name });
      fx.layers.push({ action: action.key, start, emitDuration: end - start, fadeOutMaxSeconds: 0,
        clipRoot: component.ownerPath || undefined, clip: join(dir, "Animations", localName(clip.file)) });
    }
    for (const e of signals) {
      const event = report.events[e.index];
      if (e.handled) event.handling = "controller";
      else {
        const evidence = missingParameter(receiver, controllers, e.strings[0]);
        if (evidence) {
          event.evidence = evidence;
          event.handling = "absent-parameter";
        }
        issue("没有匹配的特效参数 " + name + "/" + e.strings[0]);
      }
    }
  }
  if (!controllers.length && bindings.some(b => b.component === "Animator")) issue("存在未解析的动画组件 " + name);
  if (fx.segments.length) return fx;
}

function appearanceLayer(ctx, layer) {
  const { control, root, report, spec, issue } = ctx;
  const src = control.display, params = parameters(src);
  const machine = src.controller.m_StateMachineArray[layer.m_StateMachineIndex];
  const name = src.tos[layer.m_Binding];
  const conditions = [...machine.m_AnyStateTransitionConstantArray,
    ...machine.m_StateConstantArray.flatMap(state => state.m_TransitionConstantArray)];
  const inputs = new Set(conditions.flatMap(t => t.m_ConditionConstantArray.map(c => src.tos[c.m_EventID])));
  const evidence = { name, inputs: [...inputs], states: [] };
  report.appearance.push(evidence);
  function sample(action, end, changes) {
    const states = runLayer(src, layer, 0, end, changes, c => {
      const path = join(root, "Controllers", "Animations", localName(c.name) + ".anim");
      return { path, name: c.name, ...clipTiming(path) };
    }, issue);
    for (const [index, s] of states.entries()) {
      const until = states[index + 1]?.time ?? end;
      evidence.states.push({ action, name: s.name, clip: s.clip?.name, start: s.time, blend: s.blend });
      if (!s.clip || until <= s.time) continue;
      if (s.speed !== 1) throw new Error("展示层速度未解析 " + name);
      const hold = !Number.isFinite(until);
      const length = hold ? s.length : until - s.time;
      ctx.appearance.push({ action, layer: layer.m_StateMachineIndex, start: s.time, length, hold, clip: s.clip.path,
        period: s.loop && s.length > 0 && s.length <= length ? s.length : 0 });
    }
  }
  // Evaluate the startup layer once, then overlay the states selected by this action.
  sample("*", Infinity, []);
  for (const a of report.actions) {
    const changes = [];
    if (a.key === spec.entrance && inputs.has("TeamConfigBS")) {
      const exit = a.phases.find(p => p.name === "TeamConfig_AS");
      changes.push({ time: 0, parameter: "TabID", value: 9 }, { time: 0, parameter: "TeamConfigBS", value: true },
        { time: exit.start, parameter: "TabID", value: 1 });
    }
    for (const e of forAction(report.events, a.key)) {
      const parameter = e.strings[0], type = params.get(parameter)?.type;
      if (e.kind === 79 && e.handling === "option-trigger" && e.evidence.layer === name && inputs.has(parameter)) {
        changes.push({ time: e.time, parameter, value: true });
        continue;
      }
      if (e.kind !== 69 || !inputs.has(parameter) || ![4, 9].includes(type)) continue;
      changes.push({ time: e.time, parameter, value: type === 9 || e.floats[1] === 1 });
      report.events[e.index].handling = "appearance-parameter";
    }
    if (!changes.length) continue;
    // An exit and the next entry can write the same boolean on a single tick.
    // Keep the running startup layer when the final values never leave its defaults.
    const ticks = new Map();
    for (const input of changes) if (input.time < a.duration - 1e-5)
      ticks.set(input.time + "/" + input.parameter, input);
    if ([...ticks.values()].some(input => params.get(input.parameter)?.value !== input.value))
      sample(a.key, a.duration, changes);
  }
  evidence.dormant = !evidence.states.some(s => s.clip);
}

function bodyLayers(ctx) {
  const { spec, root, report, control } = ctx;
  const source = control.display, params = parameters(source);
  const layers = [];
  for (const layer of source.controller.m_LayerArray) {
    if (!layer.m_StateMachineIndex) continue;
    const machine = source.controller.m_StateMachineArray[layer.m_StateMachineIndex];
    const state = machine.m_StateConstantArray[machine.m_DefaultState];
    const name = source.tos[layer.m_Binding];
    const parameter = source.tos[state.m_SpeedParamID];
    const clip = stateClip(source, state);
    const prefix = "Ani_" + spec.modelName + "_";
    if (machine.m_StateConstantArray.length !== 1 || !clip?.name.startsWith(prefix) || !parameter) {
      appearanceLayer(ctx, layer);
      continue;
    }
    const speed = params.get(parameter);
    if (speed?.type !== 1 || !Number.isFinite(speed.value)) throw new Error("缺少速度参数 " + parameter);
    const file = join(root, "Animations", clip.name + ".anim");
    const changes = [];
    for (const action of report.actions) {
      for (const e of forAction(report.events, action.key)) {
        if (e.kind !== 34 || e.strings[0] !== parameter || e.floats.length !== 4) continue;
        changes.push({ action: e.action, time: e.time, value: e.floats[3] });
        report.events[e.index].handling = "layer-speed";
      }
    }
    layers.push({ name, parameter, section: clip.name.slice(prefix.length), speed: state.m_Speed,
      defaultValue: speed.value, duration: clipTiming(file).duration, changes,
      paths: layer.m_SkeletonMask.m_Data.filter(item => item.m_Weight > 0).map(item => item.m_PathHash) });
  }
  return layers;
}

// Audit Unity's resulting renderer, independently of the extractor's FBX checks.
// A layered renderer can legitimately draw the last submesh with extra materials.
export function checkBodyMeshes(model, source, actual) {
  const expected = source.renderers.filter(m => m.skinned);
  const imported = actual.filter(m => m.type === "SkinnedMeshRenderer" && m.path.startsWith(model + "/"));
  const errors = [];
  if (!expected.length) errors.push("源模型没有蒙皮网格");
  for (const mesh of expected) {
    const matches = imported.filter(r => r.path.endsWith("/" + mesh.name));
    if (matches.length !== 1) {
      errors.push(mesh.name + " 在角色本体中匹配到 " + matches.length + " 个网格");
      continue;
    }
    const [renderer] = matches;
    if (renderer.subMeshes !== mesh.triangles.length || JSON.stringify(renderer.triangles) !== JSON.stringify(mesh.triangles))
      errors.push(mesh.name + " 子网格三角面数不符");
    if (JSON.stringify(renderer.materials) !== JSON.stringify(mesh.materials))
      errors.push(mesh.name + " 材质槽名称或顺序不符");
    if (renderer.enabled !== mesh.enabled || renderer.active !== mesh.active)
      errors.push(mesh.name + " 初始显隐与原始模型不符");
  }
  return { count: expected.length, errors };
}

export function characterPlan(spec, root, output, eventDir = join(root, "Events")) {
  const integrity = json(join(root, "integrity.json"));
  if (integrity.ok !== true || integrity.errors.length || integrity.id !== spec.id ||
      integrity.modelName !== spec.modelName || integrity.stats.fbxDifferences !== 0)
    throw new Error("角色提取未通过或与配置不符 " + spec.id);
  const control = json(join(root, "Controllers", "Manekin.json"));
  const { tables: displayTables, effects: references, model } = json(join(root, "Events", "Show.json"));
  const data = optional(join(root, "Events", "Expressions.json"), null);
  const conditional = optional(join(root, "Events", "Conditional.json"), null);
  const bindings = optional(join(eventDir, "ControlBindings.json"), null);
  if (eventDir !== join(root, "Events")) {
    if (!bindings) throw new Error("指定目录缺少 ControlBindings.json " + spec.id);
    for (const name of ["Events/Show.json", "Events/Conditional.json", "Events/Expressions.json", "Controllers/Manekin.json"]) {
      const prior = join(root, name), current = join(eventDir, "..", name);
      if (existsSync(prior) !== existsSync(current) ||
          (existsSync(prior) && !readFileSync(prior).equals(readFileSync(current))))
        throw new Error("补充控制数据与原提取来源不同 " + name);
    }
  }
  if (bindings && (bindings.version !== 1 || bindings.model !== model))
    throw new Error("控制事件绑定与展示模型不符 " + spec.id);
  const direct = displayTables.concat(data?.tables ?? []);
  if (!control.bindings.length || model !== spec.modelName || control.display.name !== model + "_Manekin")
    throw new Error("展示控制器未绑定 " + spec.id);
  const actions = displayActions(control.display, spec, c => clipTiming(join(root, "Animations", localName(c.name) + ".anim")));
  if (conditional && conditional.model !== model) throw new Error("条件组与展示模型不一致 " + model);
  const inputs = displayInputs(join(eventDir, "../..", "BinOutput"), model, actions,
    direct.concat(conditional?.tables ?? []));
  const tables = inputs?.tables ?? direct;
  const events = eventTimeline(tables, actions, inputs?.byGroup);
  const report = { id: spec.id, model, actions, events, groups: tables.flatMap(t => t.groups.map(g => g.label)),
    source: { controller: control.display.name, cab: control.display.cab, pathID: control.display.pathID,
      eventTables: tables.map(({ name, cab, pathID, sha256 }) => ({ name, cab, pathID, sha256 })) },
    effects: [], materials: [], review: [], policies: { entranceCycles: spec.entranceCycles ?? 1,
      eventClock: "normalized-phase", candidateSelection: "weighted-per-playback", end: "return-to-standby" } };
  if (inputs) report.stateRouting = inputs.audit;
  const options = (spec.options ?? []).map(({ key, type, default: initial, choices }) => {
    const binding = spec.optionBindings?.[key];
    if (!binding || (type === "boolean" ? !binding.gate : !binding.presets))
      throw new Error("缺少匹配的原始控制绑定 " + key);
    return { key, binding, defaultValue: String(initial), values: choices?.map(c => c.value) ?? ["false", "true"] };
  });
  if (options.length !== Object.keys(spec.optionBindings ?? {}).length ||
      new Set(options.map(o => o.binding.gate ?? "presets")).size !== options.length)
    throw new Error("形象选项与原始控制绑定需一一对应 " + spec.id);
  const ctx = { spec, root, report, control, bindings, inputs, options, resolve: anchorLookup(root, control),
    issue: reason => { if (!report.review.includes(reason)) report.review.push(reason); } };
  if (!inputs && events.some(e => e.kind === 35 && !e.occurrences.length && /_[A-Z]$/.test(e.label)))
    ctx.issue("表情变体缺少展示状态绑定，已保留原记录，未按循环序号推断。请核对 BinOutput。");
  materials(root, root, report);
  const effects = references.map(name => buildEffect(ctx, name)).filter(Boolean);
  const binding = control.bindings[0];
  const body = json(join(root, "model.meta.json")).renderers;
  if (bindings) {
    report.source.components = displayComponents(bindings, binding);
    if (inputs) traceDisplayEvents(report, control.display, binding, inputs.abilities);
    checkIKReference(report, control.display, bindings.references);
    if (bindings.presets)
      checkPresets(report, bindings, binding, body, root, eventDir);
  }
  for (const entry of binding.embedded) {
    const folder = join(root, "Controllers", "Embedded", localName(entry.source.pathID));
    const file = join(folder, "effect.json");
    const doc = json(file);
    if (doc.source.pathID !== entry.source.pathID || doc.source.path !== entry.source.path ||
        doc.nodes[0].active !== true) throw new Error("内嵌特效不匹配 " + entry.source.path);
    const name = entry.source.path;
    effects.push({ name, embedded: name, effectJson: file, toonSource: join(folder, "ToonSource"), segments: [], layers: [] });
    report.effects.push({ name, source: entry.source, summary: doc.summary, embedded: true,
      repeatedStreams: repeatedStreams(doc.nodes) });
    materials(folder, root, report);
  }
  ctx.appearance = [];
  report.appearance = [];
  const visible = new Map();
  for (const action of actions) {
    for (const e of forAction(events, action.key)) {
      if (e.kind !== 68 || ![0, 1].includes(e.tail[0]) || !e.strings.length) continue;
      for (const path of e.strings) {
        if (!visible.has(path)) visible.set(path, []);
        visible.get(path).push({ time: e.time, action: action.key, visible: e.tail[0] === 1 });
      }
      events[e.index].handling = "renderer-visibility";
    }
  }
  const visibility = [...visible].map(([path, changes]) => ({ path, changes }));
  const preset = bindInitialPreset(inputs, report);
  if (preset) {
    if (visible.has(preset.target)) throw new Error("同一渲染器同时收到多个显隐来源 " + preset.target);
    visibility.push({ path: preset.target, initial: preset.initial, changes: preset.changes });
  }
  bindDisplayOptions(ctx, visibility, eventDir);
  report.source.rendererDefaults = bindRendererDefaults(bindings, binding, visibility, body);
  report.visibility = visibility;
  const layers = bodyLayers(ctx);
  for (const option of options) if (!option.bound) throw new Error("形象选项没有可验证的原始目标 " + option.key);
  for (const e of events.filter(e => e.handling === "option-trigger"))
    if (!report.appearance.some(layer => layer.name === e.evidence.layer &&
        layer.states.some(s => s.clip === e.evidence.clip && e.occurrences.some(t => t.time === s.start && t.action === s.action))))
      throw new Error("展示层触发未匹配原始片段 " + e.evidence.parameter);
  report.options = options.map(({ key, binding, values, defaultValue }) => ({ key, binding, values, defaultValue }));
  let expressions = new Map();
  if (conditional && !inputs) report.conditional = conditional.tables;
  if (events.some(e => e.kind === 35)) {
    if (data) {
      if (data.model !== model || !control.bindings.some(b => b.cab === data.manager.cab))
        throw new Error("表情控制器与展示预制体不一致 " + model);
      const { phases, sources } = expressionPlan(events, actions, data);
      expressions = phases;
      report.expressions = sources;
      report.expressionBindings = actions.flatMap(a => a.phases.filter(p => phases.has(p)).map(p => ({
        action: a.key, section: p.section, cycle: p.cycle, start: p.start, name: phases.get(p).name,
        shapes: phases.get(p).shapes.length,
      })));
      report.eyeKeys = data.manager.eyeKeys?.map(({ pathID, sha256, targets }) => ({ pathID, sha256, targets }));
      report.source.faceManager = { cab: data.manager.cab, pathID: data.manager.pathID, sha256: data.manager.sha256 };
    } else ctx.issue("缺少展示表情来源 Events/Expressions.json");
  }
  for (const e of events) {
    if (e.kind === 0 && effects.some(f => f.name === e.strings[0])) e.handling = "effect";
    if (e.kind === 60 && e.strings.filter(Boolean).every(s => effects.some(f => f.name === s))) e.handling = "weighted-effect";
    e.handling ??= "review";
  }
  report.unusedEffects = readdirSync(join(root, "Effects")).filter(f => !references.includes(f));
  report.layers = layers;
  report.stats = { groups: report.groups.length, events: events.length,
    pending: events.filter(e => e.handling === "review" || e.handling === "external-state").length,
    absentParameters: events.filter(e => e.handling === "absent-parameter").length,
    verifiedLimits: events.filter(e => ["neutral-endpoint", "ik-already-disabled"].includes(e.handling)).length,
    externalInputs: events.filter(e => e.evidence?.scope === "external-input").length,
    layers: layers.length, appearance: ctx.appearance.length,
    expressionPhases: expressions.size,
    repeatedStreams: report.effects.reduce((sum, e) => sum + e.repeatedStreams.length, 0),
    particles: report.effects.reduce((sum, e) => sum + e.summary.particleSystems, 0),
    embedded: effects.filter(e => e.embedded).length,
    effects: effects.length, materials: report.materials.length, shaders: new Set(report.materials.map(m => m.shader)).size };
  return { config: { id: spec.id, modelName: spec.modelName, bodyType: spec.bodyType, extractedSource: root, output,
    actions: actions.map(a => ({ key: a.key, sections: a.phases.map(p => p.section),
      phases: a.phases.map(p => expressions.has(p) ? { ...p, expression: expressions.get(p) } : p) })),
    options: options.map(({ key, values, defaultValue, presets }) => ({ key, values, defaultValue, presets })),
    effects, layers, appearance: ctx.appearance, visibility }, report };
}

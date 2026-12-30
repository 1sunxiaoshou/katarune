import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { isDeepStrictEqual } from "node:util";
import { crc32 } from "node:zlib";
import { parameters, stateClip } from "./character-controls.mjs";

const sameAsset = (a, b) => a.cab.toLowerCase() === b.cab.toLowerCase() &&
  typeof a.pathID === "string" && a.pathID === b.pathID;
const digest = raw => createHash("sha256").update(raw).digest("hex");
const one = items => items.length === 1 ? items[0] : undefined;

function componentInfo(component, owner) {
  const { script, pathID, raw } = component;
  const bytes = Buffer.from(raw, "base64");
  const enabled = !!bytes[12];
  if (bytes.length < 32 || bytes.readInt32LE(0) || bytes.readBigInt64LE(4).toString() !== owner.pathID ||
      (component.enabled !== undefined && component.enabled !== enabled))
    throw new Error("展示组件所属节点或启用状态不符 " + script);
  return { script, pathID, enabled, bytes: bytes.length, sha256: digest(bytes) };
}

export function displayComponents(bindings, prefab) {
  if (!bindings.displayComponents) return [];
  const selected = one(bindings.displayComponents.filter(b => sameAsset(b, prefab)));
  if (!selected) throw new Error("展示组件所属预制体不唯一");
  return selected.components.map(p => componentInfo(p, selected));
}

// The renderer PPtr belongs to the display prefab, not the combat mesh or
// another prefab with the same name. Slot flags have independent semantics.
export function bindRendererDefaults(bindings, prefab, visibility, body) {
  const table = one(bindings?.displayComponents?.filter(c => sameAsset(c, prefab)) ?? [])?.rendererTable;
  const pending = visibility.filter(v => v.initial === undefined);
  if (!table?.enabled) {
    // A legacy export can omit even a permanently hidden mesh with no events.
    if (table === undefined || pending.length) throw new Error("缺少展示默认显隐表，请用新版 --controls-only 补提控制数据");
    return;
  }
  if (table.script !== "MonoVisualEntityTool" || !Array.isArray(table.rows))
    throw new Error("展示默认显隐表来源无效");
  const renderers = bindings.displayMaterials.filter(m => sameAsset(prefab, { cab: m.sourceCab, pathID: m.rootID }));
  const defaults = new Map();
  for (const row of table.rows) {
    if (row.type !== "SkinnedMeshRenderer") continue;
    const mesh = one(renderers.filter(m => m.rendererID === row.rendererID));
    const node = mesh && one(prefab.nodes.filter(n => n.path === mesh.path && n.components.includes(row.type)));
    if (!node || defaults.has(mesh.path) || typeof row.visible !== "boolean" ||
        typeof mesh.enabled !== "boolean" || row.slotFlags?.length !== mesh.slots.length)
      throw new Error("展示显隐记录与渲染器不符 " + row.rendererID);
    defaults.set(mesh.path, { ...row, path: mesh.path, rendererEnabled: mesh.enabled });
  }
  for (const gate of pending) {
    const row = defaults.get(gate.path);
    if (!row) throw new Error("动作显隐目标缺少默认状态 " + gate.path);
    gate.initial = row.visible;
  }
  // The bundle starts with the body FBX's metadata. The display prefab is a
  // separate asset. Explicit startup presets and options own their targets.
  for (const { path, visible } of defaults.values()) {
    if (visibility.some(v => v.path === path)) continue;
    const name = path.split("/").at(-1);
    const mesh = one(body.filter(m => m.skinned && m.name === name));
    if (typeof mesh?.enabled !== "boolean") throw new Error("无法核对展示目标的本体显隐 " + path);
    if (visible !== mesh.enabled) visibility.push({ path, initial: visible, changes: [] });
  }
  return { script: table.script, componentID: table.componentID, cab: prefab.cab, rootID: prefab.pathID,
    rows: [...defaults.values()] };
}

// Bind the actual prefab, including the Animator owner. Other candidates can
// corroborate a missing parameter, but never supply one to the selected prefab.
export function effectReceiver(bindings, detail, controllers) {
  if (!bindings) return;
  const { name, source } = detail;
  const copies = bindings.receivers.filter(r => r.name === name);
  const selected = one(copies.filter(r => sameAsset(r, source)));
  if (!selected || selected.controllers.length !== controllers.length ||
      !controllers.every(c => one(selected.controllers.filter(p => sameAsset(p, c) &&
        p.ownerPathID === c.ownerPathID && p.ownerPath === c.ownerPath))))
    throw new Error("特效接收器与实际控制器不符 " + name);
  const plugins = selected.plugins.map(p => {
    const info = componentInfo(p, selected);
    // This layout has one aligned string followed by two words. A serialized
    // trigger reference identifies a possible receiver, not a call site.
    if (p.script === "MonoEffectPluginAnimatorPoseV2" && info.bytes === 88) {
      const raw = Buffer.from(p.raw, "base64");
      const size = raw.readInt32LE(72);
      if (raw.readInt32LE(68) === 1 && size > 0 && size <= 4 &&
          raw.subarray(76 + size, 80).every(x => x === 0)) {
        const text = raw.toString("utf8", 76, 76 + size);
        if (controllers.some(c => parameters(c).get(text)?.type === 9))
          info.triggerReference = { text, offset: 76 };
      }
    }
    return info;
  });
  const variants = (source.candidates ?? [source]).map(candidate => {
    const other = one(copies.filter(r => sameAsset(candidate, r)));
    return { cab: candidate.cab, pathID: candidate.pathID,
      sameControllers: other?.controllers.length === controllers.length && controllers.every(c =>
        one(other.controllers.filter(p => sameAsset(p, c) && p.ownerPath === c.ownerPath))) };
  });
  detail.receiver = { controllers: selected.controllers, plugins, variants };
  return detail.receiver;
}

function transitions(ctrl) {
  return ctrl.controller.m_StateMachineArray.flatMap(machine => [
    ...machine.m_AnyStateTransitionConstantArray,
    ...machine.m_StateConstantArray.flatMap(s => s.m_TransitionConstantArray),
  ]);
}

export function missingParameter(receiver, controllers, parameter) {
  if (!receiver?.variants.length || !receiver.variants.every(v => v.sameControllers) || !controllers.length) return;
  const id = crc32(parameter);
  const declared = [];
  for (const c of controllers) {
    const entries = c.controller.m_Values.m_ValueArray;
    if (!entries.every(p => c.tos[p.m_ID] && p.m_ID === crc32(c.tos[p.m_ID]) && p.m_ID !== id) ||
        transitions(c).some(edge => edge.m_ConditionConstantArray.some(p => p.m_EventID === id))) return;
    declared.push({ name: c.name, cab: c.cab, pathID: c.pathID, parameters: entries.map(p => c.tos[p.m_ID]) });
  }
  return { scope: "no-animator-parameter", parameter, id, declared, variants: receiver.variants };
}

// Resolve the exact gate, constant, integer default and transition. A player
// account state is not present in a prefab. No signal is sent in its absence.
export function parameterGate(event, controllers) {
  const [parameter, , gate] = event.strings;
  const [type, value] = event.floats;
  if (event.strings.length !== 3 || !/^OPEN_STATE_[A-Z0-9_]+$/.test(gate) || type !== 2 ||
      event.floats.length !== 2 || !Number.isInteger(value) || event.flags.join() !== "0,1,0" ||
      event.tail.some(Boolean) || event.ss2.length || event.yy.length) return;
  const c = one(controllers.filter(c => parameters(c).has(parameter)));
  if (!c) return;
  const p = parameters(c).get(parameter);
  if (p.type !== 3 || !Number.isInteger(p.value) || p.value === value) return;
  const options = [];
  for (const layer of c.controller.m_LayerArray) {
    const machine = c.controller.m_StateMachineArray[layer.m_StateMachineIndex];
    const initial = machine.m_StateConstantArray[machine.m_DefaultState];
    if (!initial || machine.m_AnyStateTransitionConstantArray.length) continue;
    for (const edge of initial.m_TransitionConstantArray) {
      const condition = one(edge.m_ConditionConstantArray);
      if (!condition || condition.m_EventID !== crc32(parameter) || condition.m_ConditionMode !== 6 ||
          condition.m_EventThreshold !== value || edge.m_HasExitTime || edge.m_TransitionDuration) continue;
      const target = machine.m_StateConstantArray[edge.m_DestinationState];
      const describe = state => ({ state: c.tos[state.m_NameID],
        clip: stateClip(c, state, layer.m_StateMachineMotionSetIndex) });
      if (target) options.push({ layer: c.tos[layer.m_Binding], from: describe(initial), to: describe(target) });
    }
  }
  if (options.length !== 1) return;
  return { scope: "external-input", gate, parameter, value, defaultValue: p.value, controller: c.name,
    ...options[0], unknown: ["account-state"] };
}

export function traceEffectEvents(report, detail, controllers, events, calls) {
  if (!detail.receiver) return;
  for (const e of events) {
    const source = report.events[e.index];
    if (e.kind === 75 && e.strings[1] === detail.name) {
      const gate = parameterGate(e, controllers);
      if (gate) source.evidence = gate;
      continue;
    }
    if (![62, 76].includes(e.kind) || !e.strings[0]) continue;
    const links = events.filter(t => t.kind === 0 &&
      (t.strings[0] === e.strings[0] || (e.kind === 76 && t.strings[1] === e.strings[0])));
    if (!links.length || !links.every(t => t.strings[0] === detail.name)) continue;
    const adjacent = events.filter(t => t.time === e.time && t.label === e.label && t.source === e.source);
    const launches = adjacent.filter(t => t.kind === 0 && t.strings[0] === detail.name);
    const signals = adjacent.filter(t => t.kind === 41 && t.strings[1] === detail.name &&
      controllers.some(c => parameters(c).has(t.strings[0])));
    source.evidence = { scope: "target-only", target: detail.name, plugins: detail.receiver.plugins.map(p => p.script),
      triggerReferences: detail.receiver.plugins.flatMap(p => p.triggerReference ? [p.triggerReference] : []),
      launches: launches.map(t => t.offset), signals: signals.map(t => ({ parameter: t.strings[0], offset: t.offset })),
      requests: calls.map(t => t.time), references: links.map(t => ({ offset: t.offset, time: t.time,
        section: t.section, asset: t.strings[0], tag: t.strings[1] ?? null })), unknown: ["operation"] };
  }
}

// The named reference lives in the same serialized pattern as the show.
// Compare the complete payload (apart from the record's byte offset).
export function checkIKReference(report, display, references) {
  if (!references?.length) return;
  const label = report.model.split("_").at(-1) + "_NoIK";
  const layers = display.controller.m_LayerArray;
  if (!layers.length || !layers.every(l => l.m_IKPass === false)) return;
  for (const table of references) {
    const ref = one(table.groups.filter(g => g.label === label));
    if (!ref || ref.events.length !== 2 || ref.events[0].value !== 0 || ref.events[1].value !== 1 ||
        !ref.events.every((e, i) => e.kind === 71 && e.tail[0] === 1 - i)) continue;
    const events = report.events.filter(e => e.kind === 71 && e.source === table.sha256);
    for (const group of new Set(events.map(e => e.label))) {
      const pair = events.filter(e => e.label === group);
      if (pair.length !== 2 || !pair.every((e, i) => Object.entries(ref.events[i])
        .every(([key, value]) => key === "offset" || isDeepStrictEqual(e[key], value)))) continue;
      const [starts, ends] = pair.map(e => e.occurrences);
      if (!starts.length || starts.length !== ends.length || !starts.every((hit, i) => {
        const end = ends[i];
        const phase = report.actions.find(a => a.key === hit.action)?.phases.find(p =>
          p.section === hit.section && p.cycle === hit.cycle && p.start === hit.time);
        if (!phase || end.section !== hit.section || end.cycle !== hit.cycle || end.action !== hit.action ||
            end.time !== phase.start + phase.length) return false;
        const state = display.controller.m_StateMachineArray[0].m_StateConstantArray[phase.index];
        return state?.m_IKOnFeet === false && display.tos[state.m_NameID] === phase.name;
      })) continue;
      for (const [i, event] of pair.entries()) {
        event.handling = "ik-already-disabled";
        event.evidence = { scope: "serialized-ik", reference: label, offset: ref.events[i].offset,
          ikPass: layers.map(l => l.m_IKPass), ikOnFeet: false, unknown: ["game-ik-callback"] };
      }
    }
  }
}

// These records can be located on the exact display states. The existence
// of a receiver does not establish gate polarity or a native callback.
export function traceDisplayEvents(report, display, prefab, abilities) {
  for (const e of report.events) {
    if (e.kind === 77 && e.strings.length === 1) {
      const node = one(prefab.nodes.filter(n => n.path === e.strings[0] && n.components.includes("SkinnedMeshRenderer")));
      if (node) e.evidence = { scope: "renderer-target", target: node.path, pathID: node.id,
        initiallyActive: node.active, unknown: ["visibility-condition"] };
    }
    if (e.kind === 78 && e.label.endsWith("_ShowBanEmoSync")) {
      const sync = one((report.source.components ?? []).filter(p => p.script === "EmoSync"));
      const ban = abilities.filter(a => Object.values(a.modifiers ?? {}).some(mod =>
        mod.modifierMixins?.some(m => m.$type === "EmoSyncBanMixin")));
      if (sync && ban.length) e.evidence = { scope: "component-target", target: sync.script, pathID: sync.pathID,
        relatedAbilities: ban.map(a => a.abilityName), unknown: ["sync-channel", "native-callback"] };
    }
    if (e.kind !== 79 || e.strings.length !== 2) continue;
    const [parameter, gate] = e.strings;
    if (!/^OPEN_STATE_[A-Z0-9_]+$/.test(gate) || parameters(display).get(parameter)?.type !== 9) continue;
    const related = abilities.flatMap(a => (a.abilityMixins ?? []).filter(m =>
      m.$type === "AttachModifierToOpenStateMixin" && Object.values(m).includes(gate))
      .map(m => ({ ability: a.abilityName, modifiers: Object.values(m).filter(Array.isArray)
        .flat().filter(key => Object.hasOwn(a.modifiers ?? {}, key)) })));
    const targets = display.controller.m_LayerArray.flatMap(layer => {
      const machine = display.controller.m_StateMachineArray[layer.m_StateMachineIndex];
      return machine.m_AnyStateTransitionConstantArray.filter(edge => edge.m_ConditionConstantArray.some(cond =>
        cond.m_ConditionMode === 1 && cond.m_EventID === crc32(parameter))).map(edge => {
        const state = machine.m_StateConstantArray[edge.m_DestinationState];
        return { layer: display.tos[layer.m_Binding], state: display.tos[state.m_NameID],
          clip: stateClip(display, state, layer.m_StateMachineMotionSetIndex)?.name };
      });
    });
    if (targets.length === 1 && related.length) e.evidence = { scope: "gated-trigger", gate, parameter,
      related, ...targets[0], unknown: ["gate-polarity", "account-state"] };
  }
}

// Bind the author's public values to verified control records. No external gate,
// shader property name or object path is taken from the runtime's user input.
export function bindDisplayOptions({ options, report, inputs }, visibility, eventDir) {
  for (const option of options) {
    if (option.bound) continue;
    const { binding, key, values, defaultValue } = option;
    if (binding.gate) {
      const off = one(report.events.filter(e => e.kind === 77 && e.ss2.length === 1 &&
        e.ss2[0] === binding.gate && e.evidence?.scope === "renderer-target" && e.occurrences.length));
      const triggers = report.events.filter(e => e.kind === 79 && e.evidence?.gate === binding.gate);
      if (!off || off.tail.some(Boolean) || !off.evidence.initiallyActive || triggers.length !== 2 ||
          !triggers.every(e => e.occurrences.length && e.evidence.layer === triggers[0].evidence.layer &&
            e.evidence.related.some(r => inputs.abilities.some(ability => ability.abilityName === r.ability &&
              r.modifiers.some(m => ability.modifiers?.[m]?.onAdded?.some(op =>
                op.$type === "SetAnimatorInt" && op.intID === "PRIVATE_EyeMaskState" && op.value === 1))))))
        throw new Error("无法核实显隐开关及展示层触发 " + key);
      const path = off.evidence.target;
      if (visibility.some(v => v.path === path)) throw new Error("显隐选项目标重复 " + path);
      const visibleValue = String(!binding.active);
      visibility.push({ path, initial: defaultValue === visibleValue, optionKey: key, visibleValue, changes: [] });
      for (const event of [off, ...triggers]) {
        event.handling = event === off ? "option-visibility" : "option-trigger";
        event.evidence = { ...event.evidence, option: key, visibleValue, unknown: [] };
      }
    } else {
      const source = report.materialPresets;
      const startup = source?.startup;
      const gate = visibility.find(v => v.path === startup?.target);
      const names = values.map(v => binding.presets[v]);
      if (!gate || names.length !== source.presets.length || new Set(names).size !== names.length ||
          names.some(name => !source.presets.some(p => p.name === name)) ||
          binding.presets[defaultValue] !== source.base || gate.changes.some(c => c.visible !== gate.initial))
        throw new Error("形态选项与初始材质或展示事件不符 " + key);
      const visible = one(startup.variants.filter(v => v.visible));
      if (!visible) throw new Error("无法唯一匹配形态显隐目标 " + key);
      gate.optionKey = key;
      gate.visibleValue = values[names.indexOf(visible.preset)];
      const original = source.presets.find(p => p.name === source.base);
      option.presets = names.map(name => {
        if (name === source.base) return { name, original: true };
        const rows = source.presets.find(p => p.name === name).rows.map(row => ({
          original: original.rows.find(r => r.key === row.key).name, name: row.name, targets: row.targets,
          properties: row.selected.filter(p => p.changed).map(({ type, name, to }) => ({ type, name, to })),
        }));
        return { name, toonSource: join(eventDir, "Presets", name, "ToonSource"), rows };
      });
      for (const e of report.events.filter(e => e.evidence?.scope === "initial-appearance")) {
        e.handling = e.kind === 64 ? "option-material-preset" : "option-visibility";
        e.evidence = { ...e.evidence, option: key, unknown: ["lerp-timing"] };
      }
    }
    option.bound = true;
  }
}

// Material JSON uses 64-bit numeric PPtrs. Never silently round them in JS.
function readMaterial(folder, name) {
  if (!/^[a-zA-Z0-9_]+$/.test(name)) throw new Error("无效预设材质名");
  const raw = readFileSync(join(folder, name + ".json"), "utf8").replace(/^\uFEFF/, "");
  const mat = JSON.parse(raw, (key, value, context) => {
    if (key !== "id" || typeof value !== "number") return value;
    if (!/^-?\d+$/.test(context?.source)) throw new Error("无法无损读取材质引用 " + name);
    return context.source;
  });
  if (mat.Name !== name) throw new Error("预设材质与引用不符 " + name);
  return mat;
}

function properties(mat) {
  const values = new Map();
  for (const { Key, Value } of mat.colors) values.set(Key, { type: 1, value: Value });
  for (const { Key, Value } of mat.floats) values.set(Key, { type: 3, value: Value });
  for (const { slot, ptr } of mat.tex) values.set(slot, { type: 5,
    value: ptr.id === "0" ? null : { cab: ptr.cab.toLowerCase(), pathID: ptr.id } });
  return values;
}

function verifyTextures(mat, folder, textures) {
  for (const { ptr } of mat.tex) {
    if (ptr.id === "0") continue;
    if (!/^-?\d+$/.test(ptr.id)) throw new Error("无效贴图引用 " + mat.Name);
    const prior = textures.get(ptr.id);
    if (prior && prior.cab !== ptr.cab) throw new Error("预设存在同 ID 跨 CAB 贴图 " + mat.Name);
    if (prior) continue;
    const stem = join(folder, ptr.id);
    const bytes = readFileSync(stem + ".tex");
    const meta = JSON.parse(readFileSync(stem + ".json", "utf8"));
    if (!meta.Name || !bytes.length) throw new Error("预设贴图缺失 " + ptr.id);
    textures.set(ptr.id, { name: meta.Name, pathID: ptr.id, cab: ptr.cab, sha256: digest(bytes) });
  }
}

// Identify the base preset through the exact PPtrs on the displayed prefab.
// A key is a lookup name, not necessarily a material or renderer name. The
// same source material can be bound to several meshes (e.g. face and brow).
export function checkPresets(report, bindings, prefab, meshes, root, eventDir) {
  const { items, ...registry } = bindings.presets;
  const slots = [];
  for (const renderer of bindings.displayMaterials) {
    if (!sameAsset(prefab, { cab: renderer.sourceCab, pathID: renderer.rootID })) continue;
    const mesh = one(meshes.filter(m => m.skinned && m.name === renderer.path.split("/").at(-1)));
    if (!mesh || mesh.materials.length !== renderer.slots.length)
      throw new Error("展示材质槽与模型不符 " + renderer.path);
    renderer.slots.forEach((asset, index) => slots.push({ ...asset, index, path: renderer.path, name: mesh.materials[index] }));
  }
  const base = one(items.filter(item => item.rows.length && item.rows.every(row =>
    slots.some(s => sameAsset(s, row) && s.name === row.name))));
  if (!base) throw new Error("未唯一定位展示模型的材质预设 " + report.model);
  const presets = [];
  for (const item of items) {
    if (!/^[A-Za-z0-9_]+$/.test(item.name) || item.path !== "BuffShader/" + item.name ||
        digest(Buffer.from(item.raw, "base64")) !== item.sha256.toLowerCase() ||
        item.rows.length !== base.rows.length || new Set(item.rows.map(r => r.key)).size !== item.rows.length)
      throw new Error("材质预设来源不符 " + item.name);
    const folder = join(eventDir, "Presets", item.name, "ToonSource");
    const textures = new Map();
    const rows = item.rows.map(row => {
      const original = one(base.rows.filter(r => r.key === row.key));
      const selector = one(item.properties.filter(p => p.pathID === row.selectors[0]));
      if (!original || !selector || row.selectors.length !== 2 || row.selectors[0] !== row.selectors[1])
        throw new Error("预设材质键或属性表不唯一 " + row.key);
      const initial = readMaterial(join(root, "ToonSource"), original.name);
      const target = readMaterial(folder, row.name);
      if (initial.shader.cab !== target.shader.cab || initial.shader.id !== target.shader.id ||
          (base === item && !isDeepStrictEqual(initial, target))) throw new Error("预设材质与原模型不符 " + row.key);
      verifyTextures(target, folder, textures);
      const from = properties(initial), to = properties(target);
      const selected = selector.properties.map(({ type, name }) => {
        const a = from.get(name), b = to.get(name);
        if (a?.type !== type || b?.type !== type) throw new Error("预设属性或数据类型不符 " + row.key + "/" + name);
        return { type, name, from: a.value, to: b.value, changed: !isDeepStrictEqual(a.value, b.value) };
      });
      const excluded = [...to.keys()].filter(k => !selected.some(p => p.name === k) && !isDeepStrictEqual(from.get(k), to.get(k)));
      const targets = slots.filter(s => sameAsset(s, original)).map(({ path, index }) => ({ path, index }));
      return { ...row, targets, selected, excluded };
    });
    presets.push({ name: item.name, path: item.path, cab: item.cab, pathID: item.pathID,
      component: item.component, sha256: item.sha256, rows, textures: [...textures.values()] });
  }
  report.materialPresets = { registry, base: base.name, presets };
  for (const e of report.events.filter(e => e.kind === 64)) {
    const paired = one(report.events.filter(t => t.kind === 65 && t.source === e.source && t.label === e.label &&
      t.value === e.value && isDeepStrictEqual(t.flags, e.flags) && t.floats.length === e.strings.length));
    if (!paired || paired.strings.length !== 1 || !e.strings.every(s => one(presets.filter(p => p.name === s)))) continue;
    const node = one(prefab.nodes.filter(n => n.path === paired.strings[0] && n.components.includes("SkinnedMeshRenderer")));
    if (!node || !slots.some(s => s.path === node.path)) continue;
    const candidates = e.strings.map((preset, i) => ({ preset, rawValue: paired.floats[i], matchesBase: preset === base.name }));
    const common = { scope: "preset-targets", candidates, target: node.path, initiallyActive: node.active,
      unknown: ["runtime-selector", "lerp-timing", "renderer-operation"] };
    e.evidence = { ...common, paired: paired.offset };
    paired.evidence = { ...common, paired: e.offset };
  }
}

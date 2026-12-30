import { createHash } from "node:crypto";
import { existsSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { isDeepStrictEqual } from "node:util";

const single = values => values.length === 1 ? values[0] : undefined;

// The actor's stateIDs select a list of event groups for each Animator state.
// Validate every visual group against both the pattern index and the local CAB.
// Never use an NPC, combat or audio group just because a suffix looks similar.
export function stateRoutes(config, index, tables, actions) {
  const states = config.stateLayers?.defaultLayer?.stateIDs;
  const dictionary = single(Object.values(index).filter(d => d && typeof d === "object" &&
    Object.keys(d).some(path => path.startsWith("Data/AnimatorEvent/"))));
  if (!states || !dictionary) throw new Error("缺少展示状态定义或事件索引");
  const byState = new Map(), byGroup = new Map(), groups = new Map();
  const selected = new Set(["ShowCharacter", ...actions.flatMap(a => a.phases.map(p => p.name))]);
  for (const t of tables) for (const g of t.groups) {
    if (groups.has(g.label)) throw new Error("同名展示事件来源不唯一 " + g.label);
    groups.set(g.label, t);
  }
  for (const [stateID, state] of Object.entries(states)) {
    for (const [name, labels] of Object.entries(state.animatorStates ?? {})) {
      if (!selected.has(name)) continue;
      if (byState.has(name) || !Array.isArray(labels) || new Set(labels).size !== labels.length)
        throw new Error("展示状态或事件组重复 " + name);
      const visual = labels.filter(label => !label.startsWith("Audio_"));
      byState.set(name, { stateID, name, labels: visual });
      for (const label of visual) {
        if (!byGroup.has(label)) byGroup.set(label, []);
        byGroup.get(label).push(name);
      }
    }
  }
  for (const state of selected) if (!byState.has(state)) throw new Error("展示状态缺少配置 " + state);
  const paths = new Map();
  for (const [path, list] of Object.entries(dictionary)) {
    if (!path.startsWith("Data/AnimatorEvent/") || !Array.isArray(list)) throw new Error("事件索引结构不符");
    for (const label of list) {
      if (!byGroup.has(label)) continue;
      if (paths.has(label)) throw new Error("事件索引来源不唯一 " + label);
      paths.set(label, path);
    }
  }
  for (const label of byGroup.keys()) {
    const source = groups.get(label);
    if (!source || source.name !== paths.get(label)?.split("/").at(-1))
      throw new Error("事件索引与提取表不符 " + label);
  }
  return { byGroup, states: [...byState.values()], paths: Object.fromEntries(paths),
    unused: [...groups.keys()].filter(key => !byGroup.has(key)) };
}

export function displayInputs(root, model, actions, sources) {
  if (!root || !existsSync(root)) return;
  const key = model.split("_").at(-1);
  if (!/^[A-Za-z0-9]+$/.test(key)) throw new Error("无效展示角色名");
  const files = [];
  function read(path) {
    const bytes = readFileSync(join(root, path));
    files.push({ path, sha256: createHash("sha256").update(bytes).digest("hex") });
    return JSON.parse(bytes.toString("utf8").replace(/^\uFEFF/, ""));
  }
  const manekin = read("Avatar/ConfigAvatar_Manekin_" + key + ".json");
  const index = read("AnimPattern/AnimPatternData.json");
  const { byGroup, ...audit } = stateRoutes(manekin, index, sources, actions);
  const tables = [], standby = [], unused = [];
  for (const t of sources) {
    const groups = [];
    for (const g of t.groups) {
      const states = byGroup.get(g.label);
      if (!states) unused.push({ ...g, source: t.sha256 });
      if (states?.includes("ShowCharacter")) standby.push({ ...g, source: t.sha256 });
      if (states?.some(n => n !== "ShowCharacter")) groups.push(g);
    }
    if (groups.length) tables.push({ ...t, groups });
  }
  const needs = kind => tables.some(t => t.groups.some(g => g.events.some(e => e.kind === kind)));
  const abilityFile = "Ability/Temp/AvatarAbilities/ConfigAbility_Avatar_" + key + ".json";
  const avatarFile = "Avatar/ConfigAvatar_" + key + ".json";
  const hasWindow = tables.some(t => t.groups.some(g => g.events.some(e => {
    const end = attachmentEnd(e);
    return end > e.value && end < 1;
  }))) && existsSync(join(root, abilityFile)) && existsSync(join(root, avatarFile));
  const avatar = needs(64) || needs(75) || hasWindow ? read(avatarFile) : null;
  const abilities = avatar || needs(79) ? read(abilityFile).map(row => row.Default).filter(Boolean) : [];
  return { byGroup, tables, abilities, avatar, audit: { ...audit, files, standby, unreferenced: unused } };
}

function referenced(inputs, ability) {
  return inputs.avatar.abilities?.some(a => a.abilityName === ability.abilityName && a.abilityID === ability.abilityName);
}

// This word is not uniformly a normalized time across event kinds or effect
// modes. Keep its original bits and require a second, explicit time source.
function attachmentEnd(e) {
  if (e.kind !== 0 || e.floats?.length !== 1 || e.floats[0] !== 2 || e.flags?.length !== 3 ||
      e.flags[1] !== Number(e.value === 0) || e.flags[2] || !Number.isInteger(e.flags[0]) ||
      e.tail.some(Boolean) || e.ss2.length || e.yy.length || e.strings.slice(1).some(Boolean)) return;
  const bytes = Buffer.alloc(4);
  bytes.writeInt32LE(e.flags[0]);
  return bytes.readFloatLE();
}

// Only the display controller selects phases. A matching ability can confirm
// the interval, but cannot supply additional states, effects or exit triggers.
export function attachmentWindow(inputs, action, events, name) {
  const states = inputs?.avatar?.stateLayers?.defaultLayer?.stateIDs?.StandbyShow?.animatorStates;
  if (!states || events.some(e => e.kind === 60 && e.strings.includes(name))) return;
  const entries = events.filter(e => e.kind === 0 && e.strings[0] === name);
  if (!entries.length || attachmentEnd(entries.at(-1)) === 1) return;
  const spans = [];
  for (const e of entries) {
    const normalizedEnd = attachmentEnd(e);
    const phase = single(action.phases.filter(p => p.section === e.section && p.cycle === e.cycle));
    const stateID = "Standby" + e.section;
    if (!phase || !Object.hasOwn(states, stateID) || !inputs.byGroup.get(e.label)?.includes(phase.name) ||
        !(e.value < normalizedEnd && normalizedEnd <= 1) || phase.length !== phase.duration ||
        e.time !== phase.start + phase.duration * e.value || (spans.length && spans.at(-1).end !== e.time)) return;
    spans.push({ stateID, source: e.source, offset: e.offset, normalizedStart: e.value, normalizedEnd,
      start: e.time, end: phase.start + phase.duration * normalizedEnd });
  }
  const found = [];
  for (const a of inputs.abilities) {
    if (!referenced(inputs, a)) continue;
    for (const m of a.abilityMixins ?? []) {
      if (m.$type !== "AttachToMultiNormalizedTimeMixin" || !Array.isArray(m.normalizedStateIDList)) continue;
      const effect = single((a.modifiers?.[m.modifierName]?.onAdded ?? []).filter(op =>
        op.$type === "AttachEffect" && op.effectPattern === name));
      if (!effect || !spans.every(s => {
        const row = single(m.normalizedStateIDList.filter(r => r.stateID === s.stateID));
        return row && Math.fround(row.normalizeStart ?? 0) === Math.fround(s.normalizedStart) &&
          Math.fround(row.normalizeEnd ?? 1) === s.normalizedEnd;
      })) continue;
      found.push({ action: action.key, ability: a.abilityName, modifier: m.modifierName, spans,
        end: spans.at(-1).end });
    }
  }
  return single(found);
}

// The effect used by an ability need not be the UI effect. Require the same
// source gate, modifier predicate and parameter/value. Do not copy the effect.
export function verifyGate(inputs, gate) {
  const matches = [];
  const owners = inputs.abilities.filter(a => referenced(inputs, a) && a.onAdded?.some(op =>
    op.$type === "AttachModifier" && a.modifiers?.[op.modifierName]?.modifierMixins?.some(m =>
      m.$type === "AttachModifierToOpenStateMixin" && Object.values(m).includes(gate.gate) &&
      Object.values(m).filter(Array.isArray).flat().some(key =>
        a.modifiers[key]?.onAdded?.some(v => v.$type === "SetGlobalValue" && v.value === gate.value)))));
  const owner = single(owners);
  if (!owner) return;
  for (const ability of inputs.abilities) {
    const modifiers = Object.entries(ability.modifiers ?? {});
    for (const mixin of ability.abilityMixins ?? []) {
      if (mixin.$type !== "AttachModifierToOpenStateMixin" || !Object.values(mixin).includes(gate.gate)) continue;
      const linked = Object.values(mixin).filter(Array.isArray).flat();
      for (const [, mod] of modifiers) for (const test of mod.onAdded ?? []) {
        if (test.$type !== "Predicated") continue;
        const predicate = single(test.targetPredicates ?? []);
        if (predicate?.$type !== "ByHasModifier" || !linked.includes(predicate.modifierName) ||
            !Object.hasOwn(ability.modifiers, predicate.modifierName)) continue;
        const success = single(test.successActions ?? []), fail = single(test.failActions ?? []);
        if (![success, fail].every(a => a?.$type === "SendEffectTrigger" && a.type === "Int" &&
            a.parameter === gate.parameter) || success.value !== gate.value ||
            success.effectPattern !== fail.effectPattern || (fail.value ?? 0) !== gate.defaultValue) continue;
        matches.push({ owner: owner.abilityName, ability: ability.abilityName, modifier: predicate.modifierName,
          relatedEffect: success.effectPattern, parameter: success.parameter, type: success.type, value: success.value });
      }
    }
  }
  return single(matches);
}

// Only an exact match between the prefab, the display entry and the ability's
// initial modifier can set the default. The selector number is not an enum we
// know: duplicate rows must agree. Never replace a complete material.
function initialPreset(inputs, base, target) {
  const matches = [];
  for (const ability of inputs.abilities) {
    if (!referenced(inputs, ability)) continue;
    for (const mixin of ability.abilityMixins ?? []) {
      if (mixin.$type !== "AttachModifierToSelfGlobalValueMixin") continue;
      const { globalValueKey, defaultGlobalValueOnCreate: initial, valueSteps, modifierNameSteps } = mixin;
      const set = single((ability.onAdded ?? []).filter(a => a.$type === "SetGlobalValue" && a.key === globalValueKey));
      if (!set || set.value !== initial || !Array.isArray(valueSteps) || !Array.isArray(modifierNameSteps) ||
          valueSteps.length !== modifierNameSteps.length + 1 || modifierNameSteps.length < 2 ||
          !valueSteps.every((v, i) => Number.isFinite(v) && (!i || v > valueSteps[i - 1]))) continue;
      const variants = [];
      for (const [i, modifier] of modifierNameSteps.entries()) {
        const mod = ability.modifiers[modifier];
        const shader = single((mod?.modifierMixins ?? []).filter(m => m.$type === "ShaderLerpMixin"));
        const renderer = single((mod?.onAdded ?? []).filter(op =>
          op.$type === "TriggerSetRenderersEnableV2" && op.renderNames?.includes(target)));
        if (!shader || !renderer) break;
        variants.push({ modifier, preset: shader.type, visible: renderer.setEnable ?? false,
          initial: initial > valueSteps[i] && initial < valueSteps[i + 1] });
      }
      if (variants.length !== modifierNameSteps.length || !variants.some(v => v.initial && v.preset === base)) continue;
      matches.push({ ability: ability.abilityName, globalValueKey, initial, valueSteps, variants });
    }
  }
  return single(matches);
}

export function bindInitialPreset(inputs, report) {
  if (!inputs || !report.materialPresets) return;
  const { base, presets } = report.materialPresets;
  const pairs = report.events.filter(e => e.kind === 64 && e.evidence?.scope === "preset-targets");
  if (!pairs.length) return;
  const { candidates, target } = pairs[0].evidence;
  const recipe = initialPreset(inputs, base, target);
  if (!recipe || !pairs.every(e => e.evidence.target === target && e.value === 0 &&
      e.flags.join() === "0,1,0" && isDeepStrictEqual(e.evidence.candidates, candidates))) return;
  if (recipe.variants.length !== presets.length || !recipe.variants.every(v =>
    presets.some(p => p.name === v.preset) && candidates.some(c => c.preset === v.preset)) ||
      !candidates.every(c => recipe.variants.some(v => v.preset === c.preset && Number(v.visible) === c.rawValue))) return;
  const initial = single(recipe.variants.filter(v => v.initial));
  const standby = inputs.audit.standby.filter(g => g.events.some(e => e.kind === 64));
  if (standby.length !== 1) return;
  function exactEntry(event) {
    return standby[0].events.some(s => Object.entries(s).every(([k, v]) => k === "offset" || isDeepStrictEqual(event[k], v)));
  }
  const changes = [];
  for (const e of pairs) {
    const linked = single(report.events.filter(x => x.kind === 65 && x.source === e.source && x.offset === e.evidence.paired));
    if (!linked || !exactEntry(e) || !exactEntry(linked) || !isDeepStrictEqual(e.occurrences, linked.occurrences)) return;
    changes.push([e, linked]);
  }
  report.materialPresets.startup = { ...recipe, target, standby: standby[0].label };
  for (const [e, linked] of changes) {
    e.handling = "initial-material-match";
    linked.handling = "renderer-visibility";
    for (const event of [e, linked]) event.evidence = { ...event.evidence, scope: "initial-appearance",
      preset: base, visible: initial.visible, unknown: ["live-form-changes", "lerp-timing"] };
  }
  return { target, initial: initial.visible,
    changes: changes.flatMap(([, e]) => e.occurrences.map(({ action, time }) => ({ action, time, visible: initial.visible }))) };
}

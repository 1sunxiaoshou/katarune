import { crc32 } from "node:zlib";
import { describe, expect, it } from "vitest";

// This is the same Node ESM planner invoked by npm run character.
const states = await import(new URL("../scripts/character-state.mjs", import.meta.url).href);
const bindings = await import(new URL("../scripts/character-bindings.mjs", import.meta.url).href);
const planner = await import(new URL("../scripts/character-controls.mjs", import.meta.url).href);
const clip = (index: number) => ({ index, name: "Ani_Avatar_Girl_Test_" + ["BS", "Loop", "AS"][index] });
const state = (name: number, index: number, transitions: unknown[] = []) => ({
  m_NameID: name, m_Speed: 1, m_CycleOffset: 0, m_TransitionConstantArray: transitions,
  m_BlendTreeConstantIndexArray: [0], m_BlendTreeConstantArray: [{ m_NodeArray: [{ m_ClipID: index }] }],
});
const condition = (id: number, mode: number, reference = 0) => ({
  m_EventID: id, m_ConditionMode: mode, m_EventThreshold: reference,
});
const transition = (to: number, exit: number | null, conditions: unknown[] = []) => ({
  m_DestinationState: to, m_HasExitTime: exit !== null, m_ExitTime: exit,
  m_HasFixedDuration: true, m_TransitionDuration: .1, m_ConditionConstantArray: conditions,
});
const display = {
  tos: { 1: "ShowCharacter", 2: "Show01_BS", 3: "Show01_Loop", 4: "Show01_AS", 5: "Show1",
    6: "TeamConfig_BS", 7: "TeamConfig_Loop", 8: "TeamConfig_AS", 9: "TabID" },
  clips: [clip(0), clip(1), clip(2)],
  controller: { m_StateMachineArray: [{ m_StateConstantArray: [
    state(1, -1, [transition(1, null, [condition(5, 1)])]),
    state(2, 0, [transition(2, 1)]), state(3, 1, [transition(3, 2)]), state(4, 2, [transition(0, .9)]),
    state(6, 0, [transition(5, .75)]), state(7, 1, [transition(6, null, [condition(9, 7, 9)])]),
    state(8, 2, [transition(0, .9)]),
  ] }] },
};
const actions = planner.displayActions(display, {
  modelName: "Avatar_Girl_Test", actions: [{ key: "show-01" }, { key: "entrance" }], entrance: "entrance",
}, () => ({ duration: 2 }));

describe("native display plan", () => {
  it("uses the display renderer reference for standby, independent of mesh, slot and event flags", () => {
    const owner = { cab: "CAB-test", pathID: "301" };
    const prefab = { ...owner, nodes: ["A", "B", "C", "D"].map(path => ({ path, components: ["SkinnedMeshRenderer"] })) };
    const displayMaterials = prefab.nodes.map(({ path }, i) => ({ rootID: owner.pathID, sourceCab: owner.cab,
      rendererID: String(9007199254740992n + BigInt(i)), path, enabled: path !== "C", slots: [{}] }));
    const rows = displayMaterials.map(({ rendererID }, i) => ({
      type: "SkinnedMeshRenderer", rendererID, visible: i === 1, slotFlags: [1],
    })).reverse();
    const table = { script: "MonoVisualEntityTool", enabled: true, rows };
    const control = { displayComponents: [{ ...owner, rendererTable: table }],
      displayMaterials: [{ ...displayMaterials[0], sourceCab: "other", path: "wrong" }, ...displayMaterials] };
    const visibility = [
      { path: "A", changes: [{ action: "show", time: 0, visible: true }] },
      { path: "B", changes: [{ action: "show", time: 0, visible: false }] },
      { path: "D", initial: true, optionKey: "toggle", changes: [] },
    ];
    const body = prefab.nodes.map(n => ({ skinned: true, name: n.path, enabled: true }));
    bindings.bindRendererDefaults(control, prefab, visibility, body);
    expect(visibility.map(v => [v.path, v.initial])).toEqual([["A", false], ["B", true], ["D", true], ["C", false]]);
    const unbound = [{ path: "A", changes: [] }];
    expect(() => bindings.bindRendererDefaults(null, prefab, unbound, body)).toThrow("--controls-only");
    expect(() => bindings.bindRendererDefaults({ displayComponents: [owner] }, prefab, [], body)).toThrow("--controls-only");
    expect(() => bindings.bindRendererDefaults({ ...control, displayMaterials: [] }, prefab, unbound, body)).toThrow("渲染器不符");
    rows.pop();
    expect(() => bindings.bindRendererDefaults(control, prefab, unbound, body)).toThrow("缺少默认状态");
  });

  it("takes authored exits, repeats only the prescribed loop and emits a desktop exit separately", () => {
    expect(actions[0].phases.map((p: { section: string }) => p.section)).toEqual(["BS", "Loop", "Loop", "AS"]);
    expect(actions[0].duration).toBe(8);
    expect(actions[1].phases[0].length).toBe(1.5);
    expect(actions[1].phases[1]).toMatchObject({ start: 1.5, desktopExit: true, exitTime: null });
    expect(actions[1].phases[2].start).toBe(3.5);
  });

  it("keeps the serialized records and orders only the evaluation copy", () => {
    const input = [{ sha256: "sample", groups: [{ label: "Manekin_Test_Show01_Loop",
      events: [{ offset: 42, value: .75 }, { offset: 128, value: .25 }] }] }];
    const plan = planner.eventTimeline(input, actions);
    expect(plan.map((e: { offset: number }) => e.offset)).toEqual([42, 128]);
    expect(planner.forAction(plan, "show-01").map((e: { time: number }) => e.time)).toEqual([2.5, 3.5, 4.5, 5.5]);
    expect(planner.forAction(plan, "entrance")).toEqual([]);
  });

  it("resolves a trigger using serialized bool defaults even when state names look reversed", () => {
    const source = {
      name: "Screen", tos: { 1: "Loop", 2: "AS", 3: "AS_Empty", 4: "Stop", 5: "Flag" },
      clips: [clip(0), clip(1), clip(2)],
      controller: {
        m_Values: { m_ValueArray: [{ m_ID: 4, m_Type: 9, m_Index: 0 }, { m_ID: 5, m_Type: 4, m_Index: 1 }] },
        m_DefaultValues: { m_BoolValues: [false, false] },
        m_StateMachineArray: [{ m_DefaultState: 0, m_StateConstantArray: [state(1, 0), state(2, 1), state(3, 2)],
          m_AnyStateTransitionConstantArray: [
            transition(1, null, [condition(4, 1), condition(5, 1)]),
            transition(2, null, [condition(4, 1), condition(5, 2)]),
          ],
        }],
      },
    };
    const stop = { time: 3, parameter: "Stop", value: true };
    const evaluate = (keys: unknown[]) => planner.runLayer(source,
      { m_StateMachineIndex: 0, m_StateMachineMotionSetIndex: 0 }, 0, 8, keys,
      () => ({ duration: 0 }), () => { throw new Error("unbound"); });
    expect(evaluate([stop]).at(-1)).toMatchObject({ name: "AS_Empty", time: 3, length: 0 });
    expect(evaluate([stop, { time: 3, parameter: "Flag", value: true }]).at(-1).name).toBe("AS");
  });

  it("checks final submesh counts and ordered material slots while allowing an authored extra pass", async () => {
    const { checkBodyMeshes } = await import(new URL("../scripts/character-plan.mjs", import.meta.url).href);
    const mesh = { name: "Body", skinned: true, triangles: [14615, 5720], materials: ["Hair", "Body01", "Overlay"],
      active: true, enabled: true };
    const imported = { ...mesh, type: "SkinnedMeshRenderer", subMeshes: 2, path: "Test/Model/Body" };
    const check = (edits: Record<string, unknown>) =>
      checkBodyMeshes("Test", { renderers: [mesh] }, [{ ...imported, ...edits }, { ...imported, path: "Effect/Body" }]);
    expect(check({}).errors).toEqual([]);
    expect(check({ triangles: [20335], subMeshes: 1, materials: ["Hair"] }).errors).toHaveLength(2);
    expect(check({ materials: ["Body01", "Hair", "Overlay"] }).errors).toHaveLength(1);
    expect(check({ active: false }).errors).toHaveLength(1);
  });

  it("aligns team expressions without guessing a variant from the number of loops", () => {
    const loop = { section: "Show_01_Loop", duration: 2, start: 3, cycle: 0 };
    const team = { section: "TeamConfig_01_BS", start: 0, cycle: 0, duration: 3 };
    const labels = ["Emo_Avatar_Test_Skill_ElementalArt_Show_01Loop_A",
      "Emo_Avatar_Test_Skill_ElementalArt_Show_01Loop_B", "Emo_Avatar_Test_TeamConfig_01BS"];
    const groups = labels.map(label => ({ label, events: [{ kind: 35, value: 0 }] }));
    const timeline = planner.eventTimeline([{ groups }], [
      { key: "show-01", phases: [loop, { ...loop, start: 5, cycle: 1 }] },
      { key: "entrance", phases: [team] },
    ]);
    expect(timeline.map((e: { occurrences: unknown[] }) => e.occurrences)).toEqual([
      [], [],
      [{ action: "entrance", section: team.section, cycle: 0, time: 0 }],
    ]);
  });

  it("binds baked expressions through the prefab slots and keeps non-shape tracks separate", () => {
    const phase = { section: "Show_01", cycle: 0, start: 0 };
    const action = { key: "show-01", phases: [phase] };
    const start = { kind: 35, value: 0, flags: [0, 1, 0], floats: [1, 0], strings: ["Cutscene/Cs_Emo_Test"],
      occurrences: [{ action: action.key, section: phase.section, cycle: 0, time: 0 }] };
    const exit = { ...start, flags: [0, 0, 3], value: 1 };
    const keys = [[-.02, 0, 0, "Infinity"], [.3, 100, 0, 0]];
    const slots = [{ slot: 0, targetType: "Component" }, { slot: 1, renderer: "Face", shape: "Mouth_A01" }];
    const mouth = { property: 0, slot: 1, keys };
    const tracks = [mouth, { property: 0, slot: 0, keys }];
    const data = { version: 1, manager: { slots }, clips: [{ name: "Cs_Emo_Test", extra: { count: 0 },
      sections: [{ duration: 1, tracks }] }] };
    const result = planner.expressionPlan([start, exit], [action], data);
    expect(result.phases.get(phase).shapes).toEqual([{ renderer: "Face", shape: "Mouth_A01", keys }]);
    expect(result.sources[0].componentSlots).toEqual([0]);
    expect(start).toMatchObject({ handling: "expression-shapes" });
    expect(exit).not.toHaveProperty("handling");
    mouth.slot = 2;
    expect(() => planner.expressionPlan([start], [action], data)).toThrow("表情通道不完整");
  });

  it("checks a paired exit only when the full phase ends in the referenced neutral pose", () => {
    const phase = { section: "Show_01", cycle: 0, start: 0, duration: 1, length: 1 };
    const action = { key: "show-01", phases: [phase] };
    const reset = "Cs_Emo_Avatar_Common_Attack_Normal";
    function check(lastValue: number, time: number, sameTable = true) {
      const clips = ["Show", reset].map((name, i) => ({ name, extra: { count: 0 },
        sections: [{ duration: 1, tracks: [{ slot: 0, keys: [[.8, i ? 0 : lastValue, 0, 0]] }] }] }));
      const events = [0, 1, 3, 3].map((mode, index) => ({
        source: index === 3 && !sameTable ? "other" : "table", label: "group", kind: 35, offset: index,
        strings: [index % 2 ? reset : "Show"], floats: [1, 0], value: index ? 1 : 0, flags: [0, index ? 0 : 1, mode],
        occurrences: [{ action: action.key, section: phase.section, cycle: 0, time: index ? time : 0 }],
      }));
      const plan = planner.expressionPlan(events, [action], {
        version: 1, manager: { slots: [{ slot: 0, renderer: "Face", shape: "Mouth" }] }, clips,
      });
      expect(plan.phases.size).toBe(1);
      return events.slice(2);
    }
    for (const e of check(0, 1)) expect(e).toMatchObject({ handling: "neutral-endpoint",
      evidence: { scope: "normal-end-shapes", shapes: 1, lastKey: .8 } });
    for (const e of [...check(12, 1), ...check(0, .9), ...check(0, 1, false)]) expect(e).not.toHaveProperty("handling");
  });

  it("requires an identical named IK pair in the same table and disabled IK on every layer", () => {
    const flags = [[0, 1, 0], [0, 0, 1]];
    const reference = [0, 1].map(value => ({
      kind: 71, value, flags: flags[value], strings: [], tail: [1 - value, 0, 0, 0], offset: value,
    }));
    const refs = [{ sha256: "pattern", groups: [{ label: "Test_NoIK", events: reference }] }];
    function check(ik: boolean, hash: string, other: number) {
      const events = reference.map((e, i) => ({ ...e, source: hash, label: "show", offset: i + 10,
        tail: [1 - i, 0, 0, other], occurrences: [{ action: "a", section: "x", cycle: 0, time: i }] }));
      const phase = { name: "Show", section: "x", index: 0, cycle: 0, start: 0, length: 1 };
      const display = { tos: { 1: "Show" }, controller: { m_LayerArray: [{ m_IKPass: false }, { m_IKPass: ik }],
        m_StateMachineArray: [{ m_StateConstantArray: [{ m_IKOnFeet: false, m_NameID: 1 }] }] } };
      bindings.checkIKReference({ model: "Avatar_Girl_Test", events, actions: [{ key: "a", phases: [phase] }] }, display, refs);
      return events;
    }
    for (const e of check(false, "pattern", 0)) expect(e).toMatchObject({ handling: "ik-already-disabled" });
    for (const e of [...check(true, "pattern", 0), ...check(false, "other", 0), ...check(false, "pattern", 1)])
      expect(e).not.toHaveProperty("handling");
  });

  it("keeps same-name effects separate by CAB, owner and exact 64-bit IDs", () => {
    const ref = { cab: "cab-a", pathID: "9007199254740992", ownerPath: "Ani", ownerPathID: "2" };
    const other = { ...ref, pathID: "9007199254740993" };
    const source = { cab: "CAB-B", pathID: "1" }, copy = { cab: "CAB-C", pathID: "3" };
    const effect = { name: "Eff", source: { ...source, candidates: [source, copy] } };
    const selected = { name: "Eff", ...source, controllers: [ref], plugins: [] };
    const second = { ...selected, ...copy, controllers: [other] };
    const ctrl = { ...ref, cab: "CAB-A", tos: { [crc32("Loop")]: "Loop" }, controller: {
      m_Values: { m_ValueArray: [{ m_ID: crc32("Loop") }] }, m_StateMachineArray: [],
    } };
    const verify = () => bindings.effectReceiver({ receivers: [second, selected] }, effect, [ctrl]);
    expect(bindings.missingParameter(verify(), [ctrl], "AS_Empty")).toBeUndefined();
    second.controllers = [ref];
    expect(bindings.missingParameter(verify(), [ctrl], "AS_Empty")).toMatchObject({ scope: "no-animator-parameter" });
    expect(bindings.missingParameter(verify(), [ctrl], "Loop")).toBeUndefined();
    selected.controllers = [{ ...ref, ownerPathID: "4" }];
    expect(verify).toThrow("特效接收器");
  });

  it("identifies a gated integer transition without injecting an account state", () => {
    const id = crc32("HasHeart");
    const edge = { ...transition(1, null, [condition(id, 6, 1)]), m_TransitionDuration: 0 };
    const ctrl = { name: "Effect", tos: { 1: "NoHeart", 2: "HasHeart", [id]: "HasHeart" }, clips: [clip(0), clip(1)],
      controller: { m_LayerArray: [{ m_StateMachineIndex: 0, m_StateMachineMotionSetIndex: 0 }],
        m_Values: { m_ValueArray: [{ m_Type: 3, m_Index: 0, m_ID: id }] }, m_DefaultValues: { m_IntValues: [0] },
        m_StateMachineArray: [{ m_DefaultState: 0, m_AnyStateTransitionConstantArray: [],
          m_StateConstantArray: [state(1, 0, [edge]), state(2, 1)] }] } };
    const event = { strings: ["HasHeart", "Eff", "OPEN_STATE_EXAMPLE"], floats: [2, 1],
      flags: [0, 1, 0], tail: [0, 0, 0, 0], ss2: [], yy: [] };
    expect(bindings.parameterGate(event, [ctrl])).toMatchObject({
      defaultValue: 0, value: 1, from: { state: "NoHeart" }, to: { state: "HasHeart" },
    });
    expect(bindings.parameterGate(event, [ctrl, ctrl])).toBeUndefined();
    expect(bindings.parameterGate({ ...event, floats: [2, 2] }, [ctrl])).toBeUndefined();
    expect(ctrl.controller.m_DefaultValues.m_IntValues).toEqual([0]);
    expect(event).not.toHaveProperty("handling");
  });

  it("bounds a continuous attachment only when the same ability confirms every display interval", () => {
    const phases = ["Show_01_BS", "Show_01_Combo_01", "Show_01_Combo_02", "Show_01_AS"]
      .map((section, i) => ({ section, name: "state" + i, start: i * 2, length: 2, duration: 2, cycle: 0 }));
    const action = { key: "show-01", phases };
    const launches = phases.map((p, i) => ({ ...p, time: p.start, label: i === 2 ? "g1" : "g" + i,
      kind: 0, offset: [10, 20, 20, 30][i], value: 0, strings: ["Eff", ""], floats: [2],
      flags: [i === 3 ? 1061158912 : 1065353216, 1, 0], tail: [0, 0, 0, 0], ss2: [], yy: [] }));
    const abilityName = "Show", modifierName = "Keep";
    const normalizedStateIDList = phases.map((p, i) => ({
      stateID: "Standby" + p.section, normalizeEnd: i === 3 ? .75 : undefined,
    }));
    const mixin = { $type: "AttachToMultiNormalizedTimeMixin", modifierName, normalizedStateIDList };
    const animatorStates = Object.fromEntries(normalizedStateIDList.map(s => [s.stateID, []]));
    const inputs = {
      byGroup: new Map([["g0", ["state0"]], ["g1", ["state1", "state2"]], ["g3", ["state3"]]]),
      avatar: { abilities: [{ abilityID: abilityName, abilityName }],
        stateLayers: { defaultLayer: { stateIDs: { StandbyShow: { animatorStates } } } } },
      abilities: [{ abilityName, abilityMixins: [mixin], modifiers: {
        Keep: { onAdded: [{ $type: "AttachEffect", effectPattern: "Eff" }] },
      } }],
    };
    const resolve = () => states.attachmentWindow(inputs, action, [
      launches[0], { kind: 76, time: 1.98, strings: ["Eff"] }, ...launches.slice(1),
    ], "Eff");
    expect(resolve()).toMatchObject({ end: 7.5, spans: [
      { offset: 10, end: 2 }, { offset: 20, end: 4 }, { offset: 20, end: 6 }, { offset: 30, end: 7.5 },
    ] });
    const last = launches[3]!, lastState = normalizedStateIDList[3]!;
    expect(last.flags).toEqual([1061158912, 1, 0]);
    expect(states.attachmentWindow(inputs, action, [launches[0], last], "Eff")).toBeUndefined();
    lastState.normalizeEnd = .92;
    expect(resolve()).toBeUndefined();
    lastState.normalizeEnd = .75;
    last.floats = [4];
    expect(resolve()).toBeUndefined();
    last.floats = [2];
    inputs.avatar.abilities.length = 0;
    expect(resolve()).toBeUndefined();
  });

  it("uses declared display states for repeated phases and keeps combat-only groups out", () => {
    const a = "Emo_Avatar_Test_Show_01Loop_A", b = "Emo_Avatar_Test_Show_01Loop_B";
    const file = "EventPattern_Test", show = { name: file, sha256: "id", groups: [a, b].map(label =>
      ({ label, events: [{ kind: 35, value: 0 }] })) };
    const config = { stateLayers: { defaultLayer: { stateIDs: { Idle: {
      animatorStates: { ShowCharacter: [], Loop: [a, "Audio_NotAVisual"] },
    } } } } };
    const source = { index: { ["Data/AnimatorEvent/Avatar/" + file]: [a, b] } };
    const plan = [{ key: "show-01", phases: [0, 1].map(cycle =>
      ({ name: "Loop", section: "Show_01_Loop", start: cycle * 2, duration: 2, cycle })) }];
    const route = states.stateRoutes(config, source, [show], plan);
    expect(route.unused).toEqual([b]);
    const records = planner.eventTimeline([show], plan, route.byGroup);
    expect(records[0].occurrences.map((o: { cycle: number }) => o.cycle)).toEqual([0, 1]);
    expect(records[1].occurrences).toEqual([]);
    expect(() => states.stateRoutes(config, source, [{ ...show, name: "Other" }], plan)).toThrow("索引与提取表");
    expect(() => states.stateRoutes(config, source, [], plan)).toThrow("索引与提取表");
  });

  it("evaluates the outgoing state before the next one enters a shared combo group", () => {
    const group = { label: "Manekin_Test_Show01_Combo", events: [
      { value: 0, offset: 77 }, { value: 1, offset: 98 },
    ] };
    const phases = [0, 1].map(i =>
      ({ section: "Show_01_Combo_0" + (i + 1), cycle: 0, start: i, duration: 1 }));
    const plan = planner.eventTimeline([{ groups: [group] }], [{ key: "show-01", phases }]);
    expect(planner.forAction(plan, "show-01").map((e: { offset: number }) => e.offset)).toEqual([77, 98, 77, 98]);
    expect(plan.map((e: { offset: number }) => e.offset)).toEqual([77, 98]);
  });

  it("accepts a startup preset only when all matching rows and state references agree", () => {
    const branch = (name: string, enable?: boolean) => ({
      modifierMixins: [{ $type: "ShaderLerpMixin", type: name }],
      onAdded: [{ $type: "TriggerSetRenderersEnableV2", renderNames: ["Hair"], setEnable: enable }],
    });
    const inputs = {
      avatar: { abilities: [{ abilityName: "Form", abilityID: "Form" }] },
      abilities: [{ abilityName: "Form", onAdded: [{ $type: "SetGlobalValue", key: "Form", value: 0 }],
        abilityMixins: [{ $type: "AttachModifierToSelfGlobalValueMixin", globalValueKey: "Form",
          defaultGlobalValueOnCreate: 0, valueSteps: [-.5, .5, 1.5], modifierNameSteps: ["one", "two"] }],
        modifiers: { one: branch("Reset"), two: branch("Change", true) } }],
      audit: { standby: [{ label: "ShowCharacter", events: [
        { kind: 64, value: 0, flags: [0, 1, 0], strings: ["Reset", "Change", "Reset"] },
        { kind: 65, value: 0, flags: [0, 1, 0], floats: [0, 1, 0] },
      ] }] },
    };
    function bind(last: number) {
      const candidates = ["Reset", "Change", "Reset"].map((preset, i) => ({ preset, rawValue: [0, 1, last][i] }));
      const events = inputs.audit.standby[0]!.events.map((e, i) => ({
        ...e, source: "table", offset: i, occurrences: [{ action: "show", time: 0 }],
        evidence: { target: "Hair", scope: "preset-targets", paired: 1 - i, candidates },
      }));
      return states.bindInitialPreset(inputs, {
        events, materialPresets: { base: "Reset", presets: [{ name: "Reset" }, { name: "Change" }] },
      });
    }
    expect(bind(0)).toEqual({ target: "Hair", initial: false, changes: [{ action: "show", time: 0, visible: false }] });
    expect(bind(1)).toBeUndefined();
    inputs.abilities[0]!.onAdded[0]!.value = 1;
    expect(bind(0)).toBeUndefined();
  });

  it("traces a name or a unique effect tag without manufacturing an exit trigger", () => {
    const launch = { index: 0, kind: 0, time: 0, strings: ["Eff", "Tag"] };
    const exit = { index: 1, kind: 76, time: .99, strings: ["Tag"] };
    const detail = { name: "Eff", receiver: { plugins: [{ script: "AnimatorPose", triggerReference: { text: "AS" } }] } };
    const report = { events: [{}, {}] };
    bindings.traceEffectEvents(report, detail, [], [launch, exit], [{ time: 0 }]);
    expect(report.events[1]).toMatchObject({ evidence: { scope: "target-only", target: "Eff", signals: [] } });
    expect(report.events[1]).not.toHaveProperty("handling");
    const other = { ...launch, strings: ["Second", "Tag"] };
    const ambiguous = { events: [{}, {}] };
    bindings.traceEffectEvents(ambiguous, detail, [], [launch, exit, other], [{ time: 0 }]);
    expect(ambiguous.events[1]).toEqual({});
  });

  it("uses a single action clock for the still and all scan frames", async () => {
    const { previewMotions } = await import(new URL("../scripts/character-preview.mjs", import.meta.url).href);
    const runtime = { actions: [{ id: "test", key: "entrance" }] };
    const plans = [{ key: "entrance", duration: 9.25, phases: [{ name: "TeamConfig_Loop", start: 2, length: 4 }] }];
    const shot = { key: "entrance", id: "test", still: 120 };
    expect(previewMotions(plans, runtime, false)).toEqual([{ ...shot, count: 120 }]);
    expect(previewMotions(plans, runtime, true)).toEqual([{ ...shot, count: 286 }]);
    expect(previewMotions([{ key: "skip" }, ...plans], runtime, true, "entrance")).toEqual([{ ...shot, count: 286 }]);
    expect(() => previewMotions(plans, runtime, true, "missing")).toThrow("找不到唯一的复查动作");
    expect(() => previewMotions(plans, { actions: [] }, true)).toThrow("动作缺失");
    expect(() => previewMotions([{ ...plans[0], duration: 31 }], runtime, true)).toThrow("超出复查范围");
  });

  it("rejects ambiguous animation input instead of selecting a nearby file", () => {
    expect(planner.stateClip(display, { ...state(3, 0), m_BlendTreeConstantIndexArray: [-1],
      m_BlendTreeConstantArray: [] })).toBeUndefined();
    expect(() => planner.stateClip(display, { ...state(3, 0), m_BlendTreeConstantIndexArray: [3] }))
      .toThrow("控制器运动索引未解析");
    expect(() => planner.stateClip({ ...display, name: "display" }, state(3, 8))).toThrow("控制器片段未解析");
    expect(() => planner.eventTimeline([{ groups: [{ label: "Missing", events: [{ value: 0 }] }] }], actions))
      .toThrow("事件组未对应动作");
  });
});

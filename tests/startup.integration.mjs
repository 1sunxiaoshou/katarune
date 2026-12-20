import assert from "node:assert/strict";
import { resolve, join } from "node:path";
import { pathToFileURL } from "node:url";
import { once } from "node:events";
import { mkdir, readFile, writeFile } from "node:fs/promises";
import { app, BrowserWindow, dialog, screen } from "electron";
import { execFile } from "node:child_process";
import { promisify } from "node:util";

const directory = process.env.KATARUNE_STARTUP_TEST_DIR;
const actionsOnly = process.env.KATARUNE_STARTUP_TEST_SCENARIO === "actions";
const backgroundsOnly = process.env.KATARUNE_STARTUP_TEST_SCENARIO === "backgrounds";
assert.ok(directory, "An isolated startup test directory is required");
app.setAppPath(process.cwd());
app.setPath("userData", join(directory, "user-data"));
app.setPath("sessionData", join(directory, "session-data"));
const gazePreferencesDirectory = join(directory, app.isPackaged ? "user-data" : "user-data-development");
const gazePreferencesPath = join(gazePreferencesDirectory, "avatar-desktop-layout.json");

// Fresh installs contain only the default character. Exercise the same import
// and per-character activation route as the app, stubbing just the file picker.
async function enableTestActions(window, character) {
  const pick = dialog.showOpenDialog;
  const scope = { characterId: character.id, packageId: character.packageId };
  try {
    for (const pack of ["interaction", "dance"]) {
      dialog.showOpenDialog = async () => ({ canceled: false, filePaths: [join(directory, pack + ".zip")] });
      await window.webContents.executeJavaScript(`(async () => {
        const api = window.katarune;
        const { token } = await api.pickActionImportFile("pack");
        const imported = await api.importAvatarActionPack({ requestId: crypto.randomUUID(), packToken: token });
        for (const action of imported) {
          await api.toggleAvatarAction({ ...${JSON.stringify(scope)}, actionId: action.id, enabled: true });
        }
      })()`);
    }
  } finally {
    dialog.showOpenDialog = pick;
  }
}

async function verifyBackgroundSelection(window, until, binding) {
  const surface = name => BrowserWindow.getAllWindows().find(item => item.webContents.getURL().includes(`surface=${name}`));
  let capsule, panel;
  const controls = async () => {
    await until(() => surface("capsule") && surface("panel"), "Desktop controls missing");
    capsule = surface("capsule"); panel = surface("panel");
    await until(() => capsule.webContents.executeJavaScript(`!!window.avatarDesktop`), "Desktop preload missing");
  };
  const state = () => panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`);
  const command = (operation, value) => panel.webContents.executeJavaScript(`window.avatarDesktop.command(${JSON.stringify({ operation, value })})`);
  const openPanel = async () => {
    capsule.focus();
    await until(() => capsule.isFocused(), "Owned capsule did not focus");
    await panel.webContents.executeJavaScript(`window.avatarDesktop.command({ operation: 'panel', value: 'more' })`);
    await until(async () => panel.isVisible() && (await state()).panelPhase === "open", "Owned panel did not open");
  };
  await controls();
  await until(async () => (await state()).presentation?.gaze === "camera", "Old gaze preference was lost");
  assert.equal((await state()).backgroundId, "film", "Old layouts must default to the original background");
  await openPanel();
  await command("mode", "immersive");
  await until(async () => (await state()).mode === "immersive", "Immersive mode did not activate");
  await openPanel();
  await until(() => panel.webContents.executeJavaScript(`!!document.querySelector('[aria-label="背景"]')`), "Background selector did not mount");
  for (const [id, label] of [["film", "动态胶片"], ["cloud-observatory", "背景1"]]) {
    await panel.webContents.executeJavaScript(`document.querySelector('[aria-label="背景"]').click()`);
    await until(() => panel.webContents.executeJavaScript(`!![...document.querySelectorAll('[cmdk-item]')].find(item => item.textContent === ${JSON.stringify(label)})`), "Background choices did not open");
    await panel.webContents.executeJavaScript(`[...document.querySelectorAll('[cmdk-item]')].find(item => item.textContent === ${JSON.stringify(label)}).click()`);
    await until(async () => (await state()).presentation.backgroundId === id, "Player did not confirm background selection");
    await until(() => panel.webContents.executeJavaScript(`document.querySelector('[aria-label="背景"]')?.textContent.includes(${JSON.stringify(label)})`), "Background selection did not render");
  }
  await command("background", "../custom.png");
  assert.equal((await state()).presentation.backgroundId, "cloud-observatory", "Invalid paths must preserve the selected background");
  await command("background", "cloud-observatory");
  await until(async () => {
    assert.equal((await state()).error, null, "Saving the background reported a desktop error");
    return JSON.parse(await readFile(gazePreferencesPath, "utf8")).backgroundId === "cloud-observatory";
  }, "Background choice did not persist");
  const saved = JSON.parse(await readFile(gazePreferencesPath, "utf8"));
  assert.equal(saved.gaze, "camera");
  assert.equal(saved.role.x, .78); assert.equal(saved.role.y, .5); assert.equal(saved.role.height, .65);
  await writeFile(join(directory, "background-selector.png"), (await panel.capturePage()).toPNG());
  await window.webContents.executeJavaScript(`window.katarune.stopAvatar()`);
  await window.webContents.executeJavaScript(`window.katarune.startAvatar(${JSON.stringify(binding)})`);
  await controls();
  await until(async () => (await state()).presentation?.backgroundId === "cloud-observatory", "Saved background did not restore after restarting the Player");
  assert.equal((await state()).mode, "desktop", "Restarting must retain transparent desktop mode");
  await capsule.webContents.executeJavaScript(`window.avatarDesktop.command({ operation: "voice" })`);
  await until(async () => {
    const prefs = JSON.parse(await readFile(gazePreferencesPath, "utf8"));
    return prefs.microphoneEnabled === true && prefs.backgroundId === "cloud-observatory";
  }, "The capsule must save microphone choice alongside the layout preferences");
  await window.webContents.executeJavaScript(`window.katarune.stopAvatar()`);
  const restored = await window.webContents.executeJavaScript(`window.katarune.startAvatar(${JSON.stringify(binding)})`);
  assert.equal(restored.voice?.desired, true, "Restarting the avatar must restore the saved microphone choice");
  await window.webContents.executeJavaScript(`window.katarune.stopAvatar()`);
}

let passed = false;
const timeout = setTimeout(() => {
  console.error(
    "[startup] Main window and Unity default character did not become ready within 90 seconds",
  );
  app.exit(1);
}, 90_000);

app.once("browser-window-created", async (_event, window) => {
  try {
    await Promise.all([
      once(window, "ready-to-show"),
      once(window.webContents, "did-finish-load"),
    ]);
    assert.equal(
      window.isVisible(),
      true,
      "The real main window must be visible, including when launched with windowsHide",
    );
    await window.webContents
      .executeJavaScript(`new Promise((resolve, reject) => {
        const deadline = Date.now() + 5000;
        const check = () => {
          if (document.querySelector('#root')?.childElementCount > 0) return resolve();
          if (Date.now() > deadline) return reject(new Error('Renderer did not mount'));
          setTimeout(check, 20);
        };
        check();
      })`);
    const state = await window.webContents.executeJavaScript(`window.katarune.getAppState()`);
    assert.equal(state.activeCharacter.packageId, "builtin:default");
    assert.notEqual(state.activeCharacter.packageThumbnailAssetId, state.activeCharacter.packagePortraitAssetId);
    const wait = selector => window.webContents.executeJavaScript(`new Promise((resolve, reject) => {
      const deadline = Date.now() + 5000; const check = () => { const element = document.querySelector(${JSON.stringify(selector)});
        if (element && (!(element instanceof HTMLImageElement) || (element.complete && element.naturalWidth > 0))) return resolve();
        if (Date.now() > deadline) return reject(new Error('Missing or unloaded ' + ${JSON.stringify(selector)})); setTimeout(check, 20); }; check();
    })`);
    if (!backgroundsOnly) {
      await wait('[data-testid="settings-launcher"]');
      await window.webContents.executeJavaScript(`document.querySelector('[data-testid="settings-launcher"]').click()`);
      await wait('[data-testid="open-diagnostics"]');
      await window.webContents.executeJavaScript(`document.querySelector('[data-testid="open-diagnostics"]').scrollIntoView({block: 'center'})`);
      await new Promise(resolve => setTimeout(resolve, 600));
      await writeFile(join(directory, "diagnostics-settings.png"), (await window.capturePage()).toPNG());
      await window.webContents.executeJavaScript(`document.querySelector('[data-testid="settings-back"]').click()`);
      await wait('.chat-character-entry .character-list-portrait img');
      const verifyCard = async selector => {
        const src = await window.webContents.executeJavaScript(`document.querySelector(${JSON.stringify(selector)}).src`);
        assert.ok(src.endsWith(state.activeCharacter.packageThumbnailAssetId));
      };
      await verifyCard('.chat-character-entry .character-list-portrait img');
      window.webContents.send("character-packages:open", state.activeCharacter.id);
      await wait('[data-testid="character-panel-appearance"] .character-asset-row');
      await verifyCard('[data-testid="character-list-item"] .character-list-portrait img');
      await new Promise(resolve => setTimeout(resolve, 350)); // Allow the 200 ms entry transition to paint before capture.
      await writeFile(join(directory, "character-packages.png"), (await window.capturePage()).toPNG());
      await window.webContents.executeJavaScript(`document.querySelector('[data-testid="character-back"]').click()`);
    }
    await wait('[data-testid="avatar-toggle"]');
    const avatar = await window.webContents.executeJavaScript(`new Promise((resolve, reject) => {
      let unsubscribe = () => {};
      const timeout = setTimeout(() => { unsubscribe(); reject(new Error('Avatar did not become ready')); }, 60000);
      unsubscribe = window.katarune.onAvatarStatus(status => {
        if (status.phase === 'ready') { clearTimeout(timeout); unsubscribe(); resolve(status); }
        else if (status.phase === 'error') { clearTimeout(timeout); unsubscribe(); reject(new Error(status.error)); }
      });
      document.querySelector('[data-testid="avatar-toggle"]').click();
    })`);
    assert.equal(avatar.phase, "ready", "The default package must pass the real Unity-to-main message validation");
    assert.equal(avatar.error, null);
    assert.equal(avatar.voice?.desired, false, "An older layout without a microphone preference must start muted");
    await new Promise(resolve => setTimeout(resolve, 1000));
    const settledAvatar = await window.webContents.executeJavaScript(`window.katarune.getAvatarStatus()`);
    assert.equal(settledAvatar.phase, "ready", "Subsequent Unity control messages must preserve the connection");
    assert.equal(settledAvatar.error, null);
    assert.deepEqual(settledAvatar.binding, avatar.binding, "The real UI binding must remain stable");
    const until = async (condition, message) => {
      const deadline = Date.now() + 5000;
      while (!await condition()) {
        assert.ok(Date.now() < deadline, message);
        await new Promise(resolve => setTimeout(resolve, 20));
      }
    };
    const desktopWindow = surface => BrowserWindow.getAllWindows().find(w => w.webContents.getURL().includes(`surface=${surface}`));
    await until(() => desktopWindow("capsule")?.isVisible(), "Capsule did not become visible");
    const capsule = desktopWindow("capsule"), panel = desktopWindow("panel");
    await until(() => capsule.webContents.executeJavaScript(`!!document.querySelector('button[aria-label="更多"]')`), "Capsule buttons did not mount");
    if (backgroundsOnly) {
      await verifyBackgroundSelection(window, until, avatar.binding);
      passed = true;
      console.log("[backgrounds] Selector, persistence, invalid paths, preserved preferences and Player restart passed: " + directory);
      return;
    }
    assert.equal(capsule.isFocused(), false);
    const capsuleBounds = capsule.getBounds();
    const clickMore = async (target) => {
      if (actionsOnly) {
        capsule.focus();
        await until(() => capsule.isFocused(), "Capsule did not focus");
        await panel.webContents.executeJavaScript(`window.avatarDesktop.command({ operation: 'panel', value: 'more' })`);
        return;
      }
      capsule.moveTop();
      const button = target ?? await capsule.webContents.executeJavaScript(`new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => {
        const r = document.querySelector('button[aria-label="更多"]').getBoundingClientRect();
        resolve({ x: Math.round(r.x + r.width / 2), y: Math.round(r.y + r.height / 2) });
      })))`);
      const currentBounds = capsule.getBounds();
      const point = screen.dipToScreenPoint({ x: currentBounds.x + button.x, y: currentBounds.y + button.y });
      const { stdout } = await promisify(execFile)("pwsh", ["-NoProfile", "-File", resolve("tests/native-desktop-click.ps1"),
        "-X", String(point.x), "-Y", String(point.y), "-WindowHandle", String(capsule.getNativeWindowHandle().readBigUInt64LE())], { windowsHide: true, timeout: 10_000 });
      const native = JSON.parse(stdout);
      assert.ok(native.clicked, `The pointer did not hit the requested desktop window; no click was sent: ${JSON.stringify(native)}`);
    };
    const panelPainted = () => panel.webContents.executeJavaScript(`(() => { const element = document.querySelector('.desktop-panel'); return element?.dataset.phase === 'open' && Number(getComputedStyle(element).opacity) > .99; })()`);
    if (!actionsOnly) {
      // A hidden native window may stop delivering animation frames. Opening must
      // depend on committed DOM, rather than waiting for an invisible paint.
      await panel.webContents.executeJavaScript(`window.startupOriginalRaf = window.requestAnimationFrame; window.requestAnimationFrame = () => 0; void 0;`);
      await clickMore();
      await until(() => panel.isVisible(), "First click must open the panel without dragging the capsule");
      await until(panelPainted, "Panel content must actually become visible after the first click");
      await panel.webContents.executeJavaScript(`window.requestAnimationFrame = window.startupOriginalRaf; delete window.startupOriginalRaf;`);
      assert.deepEqual(capsule.getBounds(), capsuleBounds);
      assert.equal((await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).panelPhase, "open");
      await panel.webContents.executeJavaScript(`window.avatarDesktop.command({ operation: "close-panel" })`);
      assert.equal(panel.isVisible(), false);
      // The native canvas must stay put while its visible capsule animates.
      const capsuleGeometryEvents = [];
      const recordCapsuleGeometry = () => capsuleGeometryEvents.push(capsule.getBounds());
      capsule.on("move", recordCapsuleGeometry);
      capsule.on("resize", recordCapsuleGeometry);
      const visibleCapsuleWidth = () => capsule.webContents.executeJavaScript(`document.querySelector('.capsule').getBoundingClientRect().width`);
      const initialCapsuleWidth = await visibleCapsuleWidth();
      const normalCapsuleWidth = async () => Math.abs(await visibleCapsuleWidth() - initialCapsuleWidth) < 1;
      // Real input focus, IME guard, rejected send and draft recovery.
      window.hide();
      const textButton = await capsule.webContents.executeJavaScript(`(() => { const r = document.querySelector('button[aria-label="文本输入"]').getBoundingClientRect(); return { x: Math.round(r.x + r.width / 2), y: Math.round(r.y + r.height / 2) }; })()`);
      await clickMore(textButton);
      await until(async () => await visibleCapsuleWidth() > initialCapsuleWidth
        && await capsule.webContents.executeJavaScript(`document.activeElement?.getAttribute('aria-label') === '桌宠消息'`), "Capsule must expand horizontally and focus its input");
      await new Promise(resolve => setTimeout(resolve, 300));
      await writeFile(join(directory, "desktop-input-empty.png"), (await capsule.capturePage()).toPNG());
      assert.equal(window.isVisible(), false, "Text input must not show the chat window");
      assert.deepEqual(capsule.getBounds(), capsuleBounds, "Opening input must preserve the native compositor surface");
      const expandedBounds = capsule.getBounds();
      const workArea = screen.getDisplayMatching(expandedBounds).workArea;
      assert.ok(expandedBounds.x >= workArea.x && expandedBounds.x + expandedBounds.width <= workArea.x + workArea.width);
      await capsule.webContents.executeJavaScript(`(() => {
        const input = document.querySelector('input[aria-label="桌宠消息"]');
        Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(input, '胶囊输入测试');
        input.dispatchEvent(new Event('input', { bubbles: true }));
      })()`);
      await capsule.webContents.executeJavaScript(`document.querySelector('input').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', isComposing: true, bubbles: true }))`);
      assert.equal(await capsule.webContents.executeJavaScript(`document.querySelector('[role="alert"]') === null`), true);
      await capsule.webContents.executeJavaScript(`document.querySelector('input').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }))`);
      await until(() => capsule.webContents.executeJavaScript(`!!document.querySelector('[role="alert"]')`), "Missing model must report a send error inside the capsule");
      assert.equal(await capsule.webContents.executeJavaScript(`document.querySelector('input').value`), "胶囊输入测试");
      await writeFile(join(directory, "desktop-input.png"), (await capsule.capturePage()).toPNG());
      capsule.webContents.sendInputEvent({ type: "keyDown", keyCode: "Escape" });
      capsule.webContents.sendInputEvent({ type: "keyUp", keyCode: "Escape" });
      await until(async () => !(await capsule.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).inputOpen
        && await normalCapsuleWidth(), "Escape must restore the visible capsule width");
      assert.deepEqual(capsule.getBounds(), capsuleBounds, "Expansion must not overwrite the saved capsule anchor");
      await capsule.webContents.executeJavaScript(`document.querySelector('button[aria-label="文本输入"]').click()`);
      await until(() => capsule.webContents.executeJavaScript(`document.activeElement?.getAttribute('aria-label') === '桌宠消息'`), "Input must focus when reopened");
      assert.equal(await capsule.webContents.executeJavaScript(`document.querySelector('input').value`), "胶囊输入测试");
      await capsule.webContents.executeJavaScript(`document.querySelector('button[aria-label="关闭输入"]').click()`);
      await until(normalCapsuleWidth, "Closing input must restore the visible capsule width");
      // Reversing a transition must not move/resize the HWND or jump its anchor.
      await capsule.webContents.executeJavaScript(`(() => {
        window.capsuleSwitchFrames = [];
        window.capsuleSwitchSampling = true;
        const sample = () => {
          const element = document.querySelector('.capsule'), r = element.getBoundingClientRect();
          window.capsuleSwitchFrames.push({ width: r.width, anchor: element.dataset.inputAnchor === 'right' ? r.right : r.left });
          if (window.capsuleSwitchSampling) requestAnimationFrame(sample);
        };
        sample();
      })()`);
      for (let index = 0; index < 6; index++) {
        await capsule.webContents.executeJavaScript(`window.avatarDesktop.command({ operation: 'input' })`);
        await new Promise(resolve => setTimeout(resolve, 60));
      }
      await until(normalCapsuleWidth, "Rapid toggles must settle at normal width");
      await capsule.webContents.executeJavaScript(`window.avatarDesktop.command({ operation: 'compact' })`);
      await until(async () => await visibleCapsuleWidth() < initialCapsuleWidth - 1, "Compact mode must make the capsule narrower");
      await capsule.webContents.executeJavaScript(`window.avatarDesktop.command({ operation: 'compact' })`);
      await until(normalCapsuleWidth, "Expanded controls must restore their visible width");
      const switchFrames = await capsule.webContents.executeJavaScript(`window.capsuleSwitchSampling = false; window.capsuleSwitchFrames`);
      assert.ok(switchFrames.length > 1);
      assert.ok(switchFrames.every(frame => Math.abs(frame.anchor - switchFrames[0].anchor) < 1), "The visible capsule anchor must remain stable throughout transitions");
      assert.deepEqual(capsuleGeometryEvents, [], "Input and compact transitions must never resize or move the transparent HWND");
      capsule.removeListener("move", recordCapsuleGeometry);
      capsule.removeListener("resize", recordCapsuleGeometry);
      await writeFile(join(directory, "capsule-switch-frames.json"), JSON.stringify(switchFrames));
      window.show();
      window.focus();
      await until(() => window.isFocused(), "The main window must finish focusing before clicking the capsule");
    }
    await clickMore();
    await until(() => panel.isVisible(), "Panel must reopen on the next click");
    await until(panelPainted, "Reopened panel content must paint");
    assert.equal((await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).presentation.gaze, "mouse", "The saved mouse toggle must survive the mode upgrade");
    for (const mode of ["camera", "mouse", "none", "camera"]) {
      const label = { camera: "镜头", mouse: "鼠标", none: "无" }[mode];
      await panel.webContents.executeJavaScript(`(() => {
        const tab = [...document.querySelectorAll('[aria-label="视线追踪"] [role="tab"]')].find(tab => tab.textContent === ${JSON.stringify(label)});
        if (!tab) throw new Error('Missing gaze mode ${mode}');
        tab.click();
      })()`);
      await until(async () => (await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).presentation.gaze === mode, `Unity did not confirm gaze mode ${mode}`);
      await until(() => panel.webContents.executeJavaScript(`document.querySelector('[aria-label="视线追踪"] [role="tab"][aria-selected="true"]')?.textContent === ${JSON.stringify(label)}`), `The gaze tab must render mode ${mode} before switching again`);
    }
    await until(async () => JSON.parse(await readFile(gazePreferencesPath, "utf8")).gaze === "camera", "The camera gaze mode must be persisted");
    const gazePreferences = JSON.parse(await readFile(gazePreferencesPath, "utf8"));
    assert.equal(gazePreferences.version, 3);
    assert.equal(gazePreferences.role.display, String(screen.getPrimaryDisplay().id));
    for (const [key, value] of Object.entries({ x: .78, y: .5, height: .65 })) assert.ok(Math.abs(gazePreferences.role[key] - value) < .001, `The gaze mode upgrade changed desktop placement ${key}`);
    await enableTestActions(window, state.activeCharacter);
    await until(async () => (await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`))
      .capabilities.actions.filter(a => a.kind === "performance").length === 2, "Shared performances must reach the real Player");
    const actions = (await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).capabilities.actions;
    await writeFile(join(directory, "desktop-panel.png"), (await panel.capturePage()).toPNG());
    const normalPanelBounds = panel.getBounds();
    const openActions = async () => {
      panel.focus(); panel.webContents.focus();
      await panel.webContents.executeJavaScript(`document.querySelector('[aria-label="动作"]').click()`);
      await until(() => panel.webContents.executeJavaScript(`!!document.querySelector('.desktop-action-content')`), "Action dropdown did not open");
    };
    const filterActions = async label => {
      await panel.webContents.executeJavaScript(`(() => {
        const item = [...document.querySelectorAll('.desktop-action-content [role="tab"]')].find(e => e.textContent === ${JSON.stringify(label)});
        if (!item) throw new Error('Missing action filter'); item.click();
      })()`);
      await until(() => panel.webContents.executeJavaScript(`document.querySelector('.desktop-action-content [role="tab"][data-active]')?.textContent === ${JSON.stringify(label)}`), "Action filter did not change");
    };
    const selectAction = async name => {
      await panel.webContents.executeJavaScript(`(() => {
        const item = [...document.querySelectorAll('.desktop-action-content [cmdk-item]')].find(e => e.textContent === ${JSON.stringify(name)});
        if (!item) throw new Error('Missing action option'); item.click();
      })()`);
      await until(() => panel.webContents.executeJavaScript(`!document.querySelector('.desktop-action-content')`), "Selection must close the dropdown");
    };
    for (const height of [normalPanelBounds.height, 320]) {
      panel.setBounds({ ...normalPanelBounds, height });
      await openActions();
      const labels = await panel.webContents.executeJavaScript(`[...document.querySelectorAll('.desktop-action-content [role="tab"]')].map(e => e.textContent)`);
      assert.deepEqual(labels, ["单次", "循环", "演出"]);
      for (const [label, kind] of [["单次", "oneShot"], ["循环", "loop"], ["演出", "performance"]]) {
        await filterActions(label);
        const items = await panel.webContents.executeJavaScript(`[...document.querySelectorAll('.desktop-action-content [cmdk-item]')].map(e => e.textContent)`);
        const labelsForKind = actions.filter(a => (a.kind ?? "oneShot") === kind)
          .sort((a, b) => Number(!!a.idle) - Number(!!b.idle)).map(a => a.label);
        assert.deepEqual(items, kind === "loop" ? ["自动待机", ...labelsForKind] : labelsForKind);
      }
      await filterActions("循环");
      await new Promise(resolve => setTimeout(resolve, 150));
      const metrics = await panel.webContents.executeJavaScript(`(() => {
        const popup = document.querySelector('.desktop-action-content'), r = popup.getBoundingClientRect(), list=popup.querySelector('[cmdk-list]');
        return { left:r.left, right:r.right, top:r.top, bottom:r.bottom, width:innerWidth, height:innerHeight, scroll:list.scrollHeight > list.clientHeight };
      })()`);
      assert.ok(metrics.left >= -1 && metrics.right <= metrics.width + 1 && metrics.top >= -1 && metrics.bottom <= metrics.height + 1, JSON.stringify(metrics));
      assert.ok(metrics.scroll, "Long filtered lists must scroll inside the control window");
      await panel.webContents.executeJavaScript(`document.querySelector('.desktop-action-content input').focus()`);
      for (const keyCode of ["End", "Home"]) {
        panel.webContents.sendInputEvent({ type:"keyDown", keyCode }); panel.webContents.sendInputEvent({ type:"keyUp", keyCode });
        await until(() => panel.webContents.executeJavaScript(`(() => {
          const list=document.querySelector('.desktop-action-content [cmdk-list]'), items=[...list.querySelectorAll('[cmdk-item]')];
          const expected=${JSON.stringify(keyCode)}==='End'?items.at(-1):items[0], selected=list.querySelector('[data-selected="true"]');
          const r=expected.getBoundingClientRect(), p=list.getBoundingClientRect();
          return selected===expected && r.top>=p.top-1 && r.bottom<=p.bottom+1;
        })()`), `Filtered dropdown keyboard navigation must keep ${keyCode} visible at height ${height}`);
      }
      await writeFile(join(directory, `desktop-actions-${height}.png`), (await panel.capturePage()).toPNG());
      await panel.webContents.executeJavaScript(`window.avatarDesktop.command({ operation:'close-panel' })`);
      await until(() => !panel.isVisible(), "Panel did not close");
      assert.equal(await panel.webContents.executeJavaScript(`!!document.querySelector('.desktop-action-content')`), false);
      await clickMore(); await until(panelPainted, "Panel must reopen without stale dropdowns");
    }
    panel.setBounds(normalPanelBounds);
    const angel = actions.find(a => a.label === "复梦天使");
    const sadWater = actions.find(a => a.label === "我的悲伤是水做的");
    const thinking = actions.find(a => a.label === "思考");
    const actualAction = async id => (await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).presentation?.action === id;
    const verifyPlaying = async name => {
      await until(() => panel.webContents.executeJavaScript(`(() => {
        const item=[...document.querySelectorAll('.desktop-action-content [data-playing="true"]')];
        return item.length===1 && item[0].textContent===${JSON.stringify(name)} && !!item[0].querySelector('svg');
      })()`), `Actual playback must select ${name}`);
    };
    await openActions(); await filterActions("演出"); await selectAction("复梦天使");
    await until(() => actualAction(angel.id), "Selecting the real dance must start the Player");
    await openActions(); await verifyPlaying("复梦天使");
    await until(() => panel.webContents.executeJavaScript(`Number(getComputedStyle(document.querySelector('.desktop-action-content')).opacity) > .99`), "Action popup must finish painting before capture");
    await writeFile(join(directory, "desktop-dance.png"), (await panel.capturePage()).toPNG());
    await selectAction("我的悲伤是水做的");
    await until(() => actualAction(sadWater.id), "A different dance must interrupt and replace the current dance");
    await openActions(); await verifyPlaying("我的悲伤是水做的");
    await filterActions("循环"); await selectAction("思考");
    await until(() => actualAction(thinking.id), "A regular action must interrupt the dance and take over");
    await openActions(); await verifyPlaying("思考"); await selectAction("自动待机");
    await until(async () => !(await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).presentation?.playingActions?.length,
      "Automatic idle must release manual actions");
    await openActions(); await verifyPlaying("自动待机"); await selectAction("思考");
    await until(() => actualAction(thinking.id), "Loop must remain available after automatic idle");
    await openActions(); await verifyPlaying("思考"); await selectAction("思考");
    await until(async () => !(await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).presentation?.action, "Clicking the selected loop must stop it and restore idle");
    await openActions(); await filterActions("演出");
    assert.equal(await panel.webContents.executeJavaScript(`document.querySelectorAll('.desktop-action-content [data-playing="true"]').length`), 0);
    await until(() => panel.webContents.executeJavaScript(`document.querySelector('[aria-label="动作"]').textContent === "自动待机"`), "After stopping, the trigger must show automatic idle");
    await selectAction("复梦天使"); await until(() => actualAction(angel.id), "Dance must remain playable after interruption");
    await openActions(); await filterActions("循环"); await selectAction("自动待机");
    await until(async () => !(await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).presentation?.action,
      "Automatic idle must stop a dance");
    await openActions(); await verifyPlaying("自动待机"); await filterActions("演出"); await selectAction("复梦天使");
    await until(() => actualAction(angel.id), "Dance must replay after automatic idle");
    await openActions(); await selectAction("复梦天使");
    await until(async () => !(await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).presentation?.action, "Clicking the selected dance must stop it directly");
    assert.equal((await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).error, null);
    const openedPanel = await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`);
    assert.equal(openedPanel.presentation.gaze, "camera", "Dance switching and stopping must preserve the selected gaze mode");
    if (actionsOnly) {
      passed = true;
      console.log("[actions] Loop and dance switching, manual idle and keyboard navigation passed");
      return;
    }
    window.focus();
    await until(() => !panel.isVisible(), "Clicking away must still dismiss the panel");
    await panel.webContents.executeJavaScript(`window.avatarDesktop.command({ operation: "panel-ready", value: ${JSON.stringify(String(openedPanel.panelRevision))} })`);
    assert.equal(panel.isVisible(), false, "A stale readiness message must not reopen a closed panel");
    await clickMore();
    await until(panelPainted, "Panel must reopen for mode selection");
    await panel.webContents.executeJavaScript(`(() => {
      const immersive = [...document.querySelectorAll('[role="tab"]')].find(element => element.textContent === '沉浸');
      if (!immersive) throw new Error('Immersive mode entry is missing');
      immersive.click();
    })()`);
    await until(async () => (await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).mode === "immersive", "Mode entry did not reach main");
    await new Promise(resolve => setTimeout(resolve, 1200));
    const immersive = await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`);
    assert.equal(immersive.status.phase, "ready");
    assert.equal(immersive.cameraView, "center");
    assert.equal(immersive.adjusting, false);
    // Windows may keep the Electron panel focused when foreground activation
    // of Unity is denied. Reuse an open panel; clicking More would close it.
    if (!panel.isVisible()) await clickMore();
    await until(panelPainted, "Immersive panel must stay accessible");
    await writeFile(join(directory, "immersive-panel.png"), (await panel.capturePage()).toPNG());
    await panel.webContents.executeJavaScript(`window.avatarDesktop.command({ operation: 'camera-view', value: 'closeup' })`);
    await new Promise(resolve => setTimeout(resolve, 1200));
    const closeup = await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`);
    assert.equal(closeup.status.phase, "ready");
    assert.equal(closeup.cameraView, "closeup");
    // Escape from either Electron control surface must return to the desktop.
    capsule.focus();
    capsule.webContents.sendInputEvent({ type: "keyDown", keyCode: "Escape" });
    capsule.webContents.sendInputEvent({ type: "keyUp", keyCode: "Escape" });
    await until(async () => (await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).mode === "desktop", "Escape from capsule did not exit immersive mode");
    await new Promise(resolve => setTimeout(resolve, 1100));
    assert.equal((await panel.webContents.executeJavaScript(`window.avatarDesktop.getState()`)).status.phase, "ready");
    await writeFile(join(directory, "avatar-startup.json"), JSON.stringify({ avatar, settledAvatar }, null, 2));
    const stoppedAvatar = await window.webContents.executeJavaScript(`window.katarune.stopAvatar()`);
    assert.equal(stoppedAvatar.phase, "stopped");
    passed = true;
    console.log("[startup] Default avatar, filtered dropdown, selected playback and real dance switching/stop, native panels and immersive controls passed: " + directory);
  } catch (error) {
    console.error(error);
  } finally {
    clearTimeout(timeout);
    app.quit();
  }
});
app.once("will-quit", () => {
  if (!passed) app.exit(1);
});
await mkdir(gazePreferencesDirectory, { recursive: true });
await writeFile(gazePreferencesPath, JSON.stringify({
  version: backgroundsOnly ? 3 : 2,
  role: { display: "startup-primary", x: .78, y: .5, height: .65 },
  capsule: { display: "startup-primary", x: .95, y: .95, height: 1 },
  yaw: 0, pitch: 4, gaze: backgroundsOnly ? "camera" : true, outline: false,
}));
await import(pathToFileURL(resolve("out/main/index.js")).href);

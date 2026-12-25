import { prepareDataDirectory } from "../src/main/dataDirectory";
import { OperationRejected } from "../src/main/diagnostics/operationRejected";
import { emptyAppSettings } from "./defaultSettings";
import { runMemoryIntegration } from "./memory.integration";
import { runAgentToolIntegration, runImageReferenceIntegration } from "./agent-tools.integration";
import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import BetterSqlite3 from "better-sqlite3";
import {
  validateModelMetadata,
  validateModelSettings,
  validateProviderSettings,
} from "../src/main/ai/providerDefinitions";
import { openDatabase, type DatabaseRuntime } from "../src/main/database/database";

const configValidator = {
  validateModelMetadata,
  validateModelSettings,
  validateProviderSettings,
};

const threadId = "restart-recovery-thread";
const secondThreadId = "second-character-thread";
const secondCharacterId = "33333333-3333-4333-8333-333333333333";
const message = {
  id: "restart-recovery-message",
  parent_id: null,
  format: "ai-sdk/v6",
  content: {
    role: "user",
    parts: [{ type: "text", text: "重启后仍然存在" }],
  },
} as const;
const providerConfigRequest = {
  displayName: "本地兼容端点",
  providerType: "openai-compatible",
  baseUrl: "http://127.0.0.1:1234/v1",
  settings: { supportsStructuredOutputs: false },
  enabled: true,
} as const;
const modelConfigRequest = {
  modelType: "languageModel",
  modelId: "local-chat",
  displayName: "本地聊天模型",
  metadata: null,
  settings: { temperature: 0.7, maxOutputTokens: 512 },
  enabled: true,
} as const;

const root = mkdtempSync(join(tmpdir(), "katarune-database-test-"));
const oldProfile = join(root, "katarune");
mkdirSync(join(oldProfile, "assets"), { recursive: true });
writeFileSync(join(oldProfile, "katarune.sqlite"), "old database");
writeFileSync(join(oldProfile, "assets", "portrait"), "old portrait");
const userDataPath = prepareDataDirectory(root, true);
assert.notEqual(userDataPath, prepareDataDirectory(root, false));
const deletionUserDataPath = mkdtempSync(join(tmpdir(), "katarune-character-delete-test-"));
let runtime: DatabaseRuntime | undefined;
let deletionRuntime: DatabaseRuntime | undefined;

try {
  runtime = openDatabase({
    userDataPath,
    appPath: process.cwd(),
    configValidator,
  });
  assert.deepEqual(runtime.getAppSettings(), emptyAppSettings);
  assert.deepEqual(runtime.getAgentToolOverrides(), {});
  runtime.setAgentToolEnabled({ scope: "chat", id: "system:get_current_time", enabled: false });
  runtime.setAgentToolEnabled({ scope: "desktop", id: "provider:deepseek_search", enabled: true });
  runtime.setAgentToolEnabled({ scope: "diary", id: "system:memory", enabled: false });
  const initialCharacterId = runtime.getAppState().activeCharacter.id;
  // Fail the permission INSERT after the thread INSERT to verify real SQLite rollback.
  const atomicThreadId = "atomic-permission-thread";
  const atomicSqlite = new BetterSqlite3(join(userDataPath, "katarune.sqlite"));
  try {
    atomicSqlite.exec(`CREATE TRIGGER fail_initial_permission BEFORE INSERT ON thread_tool_access
      WHEN NEW.thread_id = 'atomic-permission-thread'
      BEGIN SELECT RAISE(ABORT, 'synthetic initial permission failure'); END;`);
    assert.throws(() => runtime!.initializeThread(atomicThreadId, initialCharacterId, "chat", "full-access"), /synthetic initial permission failure/);
    assert.equal(atomicSqlite.prepare('SELECT id FROM threads WHERE id = ?').get(atomicThreadId), undefined);
    assert.equal(atomicSqlite.prepare('SELECT thread_id FROM thread_tool_access WHERE thread_id = ?').get(atomicThreadId), undefined);
    atomicSqlite.exec('DROP TRIGGER fail_initial_permission');
    runtime.initializeThread(atomicThreadId, initialCharacterId, "chat", "full-access");
    assert.equal(runtime.getThreadToolAccess(atomicThreadId, initialCharacterId).mode, "full-access");
    runtime.setThreadToolMode(atomicThreadId, initialCharacterId, "request-approval");
    runtime.initializeThread(atomicThreadId, initialCharacterId, "chat", "full-access");
    assert.equal(runtime.getThreadToolAccess(atomicThreadId, initialCharacterId).mode, "request-approval", 'retry must not reset existing permissions');
    assert.throws(() => runtime!.initializeThread("invalid-live-permission", initialCharacterId, "live", "full-access"));
    assert.equal(atomicSqlite.prepare('SELECT id FROM threads WHERE id = ?').get("invalid-live-permission"), undefined);
    runtime.deleteThread(atomicThreadId, initialCharacterId);
  } finally {
    atomicSqlite.exec('DROP TRIGGER IF EXISTS fail_initial_permission');
    atomicSqlite.close();
  }
  await runAgentToolIntegration(runtime, userDataPath);
  await runImageReferenceIntegration(configValidator);
  runtime.initializeThread(threadId, initialCharacterId);
  runtime.appendThreadMessage({
    threadId,
    characterId: initialCharacterId,
    message,
    assetIds: [],
  });
  const attachmentId = "55555555-5555-4555-8555-555555555555";
  runtime.registerReadyAsset({
    id: attachmentId,
    kind: "chat_attachment",
    storageKey: attachmentId,
    mimeType: "application/octet-stream",
    byteSize: 4,
    sha256: "b".repeat(64),
    originalName: "测试附件.bin",
  });
  runtime.appendThreadMessage({
    threadId,
    characterId: initialCharacterId,
    message: {
      id: "message-with-attachment",
      parent_id: message.id,
      format: "ai-sdk/v6",
      content: {
        role: "user",
        parts: [
          {
            type: "file",
            mediaType: "application/octet-stream",
            filename: "测试附件.bin",
            url: `katarune-asset://asset/${attachmentId}`,
          },
        ],
      },
    },
    assetIds: [attachmentId],
  });
  assert.equal(
    runtime.deleteUnreferencedChatAttachment(attachmentId),
    false,
    "消息引用存在时不得释放附件",
  );
  assert.equal(
    runtime.fetchThreadChatAttachment(
      threadId,
      initialCharacterId,
      attachmentId,
    ).id,
    attachmentId,
    "历史图片工具应只能通过会话范围查询附件",
  );
  assert.throws(
    () =>
      runtime?.fetchThreadChatAttachment(
        "another-thread",
        initialCharacterId,
        attachmentId,
      ),
    (error: unknown) => error instanceof OperationRejected && error.reasonCode === "resource-unavailable",
  );
  assert.deepEqual(
    runtime.deleteThreadMessages(threadId, initialCharacterId, [
      "message-with-attachment",
    ]),
    [attachmentId],
    "删除消息只应返回本次可能失去引用的附件",
  );
  assert.equal(
    runtime.deleteUnreferencedChatAttachment(attachmentId),
    true,
    "消息删除后应允许释放无引用附件",
  );
  const persistentAttachmentId = "66666666-6666-4666-8666-666666666666";
  runtime.registerReadyAsset({
    id: persistentAttachmentId,
    kind: "chat_attachment",
    storageKey: persistentAttachmentId,
    mimeType: "image/png",
    byteSize: 4,
    sha256: "c".repeat(64),
    originalName: "重启恢复.png",
  });
  runtime.appendThreadMessage({
    threadId,
    characterId: initialCharacterId,
    message: {
      id: "persistent-attachment-message",
      parent_id: message.id,
      format: "ai-sdk/v6",
      content: {
        role: "user",
        parts: [
          {
            type: "file",
            mediaType: "image/png",
            filename: "重启恢复.png",
            url: `katarune-asset://asset/${persistentAttachmentId}`,
          },
        ],
      },
    },
    assetIds: [persistentAttachmentId],
  });
  const oversizedAttachmentId = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
  runtime.registerReadyAsset({
    id: oversizedAttachmentId,
    kind: "chat_attachment",
    storageKey: oversizedAttachmentId,
    mimeType: "application/octet-stream",
    byteSize: 25 * 1024 * 1024 + 1,
    sha256: "e".repeat(64),
    originalName: "oversized.bin",
  });
  assert.throws(
    () =>
      runtime?.appendThreadMessage({
        threadId,
        characterId: initialCharacterId,
        message: { ...message, id: "oversized-attachment-message" },
        assetIds: [oversizedAttachmentId],
      }),
    /不可用/,
    "消息事务必须复验单文件大小",
  );
  assert.equal(runtime.deleteUnreferencedChatAttachment(oversizedAttachmentId), true);

  const totalLimitAttachmentIds = [
    "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
    "cccccccc-cccc-4ccc-8ccc-cccccccccccc",
    "dddddddd-dddd-4ddd-8ddd-dddddddddddd",
  ];
  for (const id of totalLimitAttachmentIds) {
    runtime.registerReadyAsset({
      id,
      kind: "chat_attachment",
      storageKey: id,
      mimeType: "application/octet-stream",
      byteSize: 20 * 1024 * 1024,
      sha256: "f".repeat(64),
      originalName: `${id}.bin`,
    });
  }
  assert.throws(
    () =>
      runtime?.appendThreadMessage({
        threadId,
        characterId: initialCharacterId,
        message: { ...message, id: "total-limit-attachment-message" },
        assetIds: totalLimitAttachmentIds,
      }),
    /50 MiB/,
    "消息事务必须复验附件总大小",
  );
  for (const id of totalLimitAttachmentIds) {
    assert.equal(runtime.deleteUnreferencedChatAttachment(id), true);
  }
  const providerConfig = runtime.createProviderConfig(providerConfigRequest);
  assert.throws(
    () =>
      runtime?.createProviderConfig({
        ...providerConfigRequest,
        displayName: "非法设置供应商",
        settings: { apiKey: "must-not-be-persisted" },
      }),
    /unrecognized|Invalid input/i,
    "Provider Definition 必须在持久化前拒绝未声明设置",
  );
  const duplicateProviderConfig = runtime.createProviderConfig(providerConfigRequest);
  assert.notEqual(duplicateProviderConfig.id, providerConfig.id);
  runtime.deleteProviderConfig(duplicateProviderConfig.id);
  const modelConfig = runtime.createModelConfig({
    providerConfigId: providerConfig.id,
    ...modelConfigRequest,
  });
  const speechModelConfig = runtime.createModelConfig({
    providerConfigId: providerConfig.id,
    modelType: "speechModel",
    modelId: "gpt-4o-mini-tts",
    displayName: "测试声音模型",
    metadata: {
      voices: [{ id: "alloy", displayName: "Alloy" }],
    },
    settings: { defaultVoiceId: "alloy" },
    enabled: true,
  });
  assert.throws(
    () =>
      runtime?.updateAppSettings({
        defaultLanguageModelConfigId: speechModelConfig.id,
      }),
    /语言模型/,
  );
  assert.deepEqual(
    runtime.updateAppSettings({
      defaultLanguageModelConfigId: modelConfig.id,
    }),
    { ...emptyAppSettings, defaultLanguageModelConfigId: modelConfig.id },
  );
  assert.throws(() => runtime?.updateAppSettings({ defaultSpeechModelConfigId: modelConfig.id }), /语音/);
  runtime.updateAppSettings({ defaultSpeechModelConfigId: speechModelConfig.id, defaultSpeechVoice: "alloy" });
  runtime.updateAppSettings({ defaultAsrModel: null });
  assert.equal(runtime.getAppSettings().defaultSpeechVoice, "alloy");
  assert.equal(runtime.getAppSettings().defaultAsrModel, "sensevoice-small-int8");
  runtime.updateAppSettings({ defaultAsrModel: "sensevoice-small-int8" });
  assert.equal(runtime.fetchCharacter(initialCharacterId).useDefaultSpeechModel, false);
  const inherited = runtime.updateCharacter({ id: initialCharacterId, useDefaultSpeechModel: true, useDefaultSpeechVoice: true });
  assert.equal(inherited.useDefaultSpeechVoice, true);
  runtime.updateCharacter({ id: initialCharacterId, useDefaultSpeechModel: false, useDefaultSpeechVoice: false });
  assert.throws(
    () =>
      runtime?.createModelConfig({
        providerConfigId: providerConfig.id,
        modelType: "languageModel",
        modelId: "invalid-language-settings",
        displayName: null,
        metadata: null,
        settings: { topP: 2 },
        enabled: true,
      }),
    /too big|Invalid input/i,
    "Language Capability Schema 必须在持久化前校验 settings",
  );
  assert.throws(
    () =>
      runtime?.createModelConfig({
        providerConfigId: providerConfig.id,
        modelType: "speechModel",
        modelId: "invalid-speech-settings",
        displayName: null,
        metadata: null,
        settings: { temperature: 0.2 },
        enabled: true,
      }),
    /Invalid input/i,
    "Speech Capability Schema 必须拒绝未声明的 settings",
  );
  assert.throws(
    () =>
      runtime?.createModelConfig({
        providerConfigId: providerConfig.id,
        ...modelConfigRequest,
      }),
    /already exists/,
  );
  assert.throws(
    () => runtime?.createModelConfig({
      providerConfigId: providerConfig.id,
      ...modelConfigRequest,
      modelType: "embeddingModel",
      settings: null,
    }),
    /already exists/,
    "同一 Provider 下的 modelId 只能配置一次",
  );
  const defaultCharacter = runtime.listCharacters().characters[0];
  assert.ok(defaultCharacter);
  assert.equal(defaultCharacter.name, "春原心奈");
  assert.equal(defaultCharacter.modelConfigId, null);
  assert.equal(defaultCharacter.speechModelConfigId, null);
  assert.equal(defaultCharacter.speechVoice, null);
  let updatedCharacter = runtime.updateCharacter({
    id: defaultCharacter.id,
    name: "已更新的测试角色",
    modelConfigId: modelConfig.id,
    speechModelConfigId: speechModelConfig.id,
    speechVoice: "alloy",
    systemPrompt: "数据库配置优先于默认配置。",
  });
  assert.equal(updatedCharacter.name, "已更新的测试角色");
  updatedCharacter = runtime.updateCharacter({
    id: defaultCharacter.id,
    speechModelConfigId: speechModelConfig.id,
    speechVoice: "not-in-catalog",
  });
  assert.equal(updatedCharacter.speechVoice, "not-in-catalog");
  assert.throws(
    () =>
      runtime?.updateCharacter({
        id: defaultCharacter.id,
        speechModelConfigId: null,
      }),
    /同时配置或同时清空/,
  );
  const isolatedPermissionThread = "permission-isolation-thread";
  runtime.initializeThread(isolatedPermissionThread, defaultCharacter.id);
  assert.deepEqual(runtime.getThreadToolAccess(threadId, defaultCharacter.id), { mode: "request-approval", directories: [] });
  runtime.setThreadToolMode(threadId, defaultCharacter.id, "full-access");
  const persistedDirectoryGrant = runtime.grantThreadDirectory(threadId, defaultCharacter.id, userDataPath, "read");
  const mcpConfig = {
    id: "00000000-0000-4000-8000-000000000081", name: "MCP 重启保持", enabled: true,
    transport: { type: "http" as const, url: "https://example.invalid/mcp", headerKeys: ["X-Fixture"], hasBearerToken: true },
    credentialRef: "safe-storage/00000000-0000-4000-8000-000000000082",
  };
  runtime.saveMcpConfig(mcpConfig);
  // Simulate an interrupted package change between preparation and publication.
  const marker = { id: "unconfirmed-change", characterId: defaultCharacter.id, packageId: "builtin:default", version: "1.1.0", actionId: null };
  assert.throws(() => runtime!.stageAvatarChange(marker, "wrong-owner"));
  runtime.stageAvatarChange(marker, "builtin:default");
  assert.deepEqual(runtime.getThreadToolAccess(isolatedPermissionThread, defaultCharacter.id), { mode: "request-approval", directories: [] });
  runtime.close();
  runtime = undefined;

  const setupSqlite = new BetterSqlite3(join(userDataPath, "katarune.sqlite"));
  try {
    setupSqlite.pragma("foreign_keys = ON");
    assert.equal(setupSqlite.prepare("SELECT id FROM pending_avatar_changes").pluck().get(), marker.id);
    setupSqlite
      .prepare(`
        INSERT INTO characters (
          id, name, portrait_asset_id, model_config_id, system_prompt, created_at, updated_at
        ) VALUES (?, ?, NULL, NULL, ?, ?, ?)
      `)
      .run(secondCharacterId, "第二测试角色", "你是第二测试角色。", Date.now(), Date.now());
  } finally {
    setupSqlite.close();
  }

  runtime = openDatabase({
    userDataPath,
    appPath: process.cwd(),
    configValidator,
  });
  assert.deepEqual(runtime.getAppSettings(), {
    ...emptyAppSettings,
    defaultSpeechModelConfigId: speechModelConfig.id, defaultSpeechVoice: "alloy",
    defaultLanguageModelConfigId: modelConfig.id,
  });
  const restoredCharacterId = runtime.getAppState().activeCharacter.id;
  assert.equal(runtime.fetchCharacter(restoredCharacterId).packageId, "builtin:default");
  const recovered = new BetterSqlite3(join(userDataPath, "katarune.sqlite"), { readonly: true });
  try {
    assert.equal(recovered.prepare("SELECT count(*) FROM pending_avatar_changes").pluck().get(), 0);
    assert.deepEqual(recovered.pragma("foreign_key_check"), []);
  } finally { recovered.close(); }
  assert.deepEqual(runtime.getAgentToolOverrides(), {
    chat: { "system:get_current_time": false }, desktop: { "provider:deepseek_search": true }, diary: { "system:memory": false },
  });
  runtime.setAgentToolEnabled({ scope: "chat", id: "system:get_current_time", enabled: true });
  assert.deepEqual(runtime.getAgentToolOverrides(), { chat: {}, desktop: { "provider:deepseek_search": true }, diary: { "system:memory": false } });
  assert.deepEqual(runtime.fetchMcpConfig(mcpConfig.id), mcpConfig, "MCP 配置和不透明凭据引用需要跨重启保持");
  runtime.saveMcpConfig({ ...mcpConfig, enabled: false });
  assert.equal(runtime.fetchMcpConfig(mcpConfig.id).enabled, false);
  runtime.deleteMcpConfig(mcpConfig.id);
  assert.deepEqual(runtime.listMcpConfigs(), []);
  assert.deepEqual(runtime.getThreadToolAccess(threadId, restoredCharacterId), { mode: "full-access", directories: [persistedDirectoryGrant] });
  assert.deepEqual(runtime.getThreadToolAccess(isolatedPermissionThread, restoredCharacterId), { mode: "request-approval", directories: [] });
  assert.throws(() => runtime?.getThreadToolAccess(threadId, secondCharacterId), OperationRejected);
  assert.throws(() => runtime?.setThreadToolMode(threadId, secondCharacterId, "full-access"), OperationRejected);
  assert.throws(() => runtime?.grantThreadDirectory(threadId, secondCharacterId, userDataPath, "read-write"), OperationRejected);
  assert.throws(() => runtime?.revokeThreadDirectory(threadId, secondCharacterId, persistedDirectoryGrant.id), OperationRejected);
  runtime.revokeThreadDirectory(isolatedPermissionThread, restoredCharacterId, persistedDirectoryGrant.id);
  assert.equal(runtime.getThreadToolAccess(threadId, restoredCharacterId).directories.length, 1);
  runtime.revokeThreadDirectory(threadId, restoredCharacterId, persistedDirectoryGrant.id);
  runtime.setThreadToolMode(threadId, restoredCharacterId, "request-approval");
  assert.deepEqual(runtime.getThreadToolAccess(threadId, restoredCharacterId), { mode: "request-approval", directories: [] });
  runtime.deleteThread(isolatedPermissionThread, restoredCharacterId);
  assert.equal(
    runtime.fetchAsset("00000000-0000-4000-8000-000000000002").kind,
    "character_portrait",
    "默认立绘在重启后仍应属于立绘类别",
  );
  assert.equal(
    runtime.deleteUnreferencedChatAttachment(persistentAttachmentId),
    false,
    "重启后消息引用仍应保护附件",
  );
  assert.match(
    JSON.stringify(runtime.loadThreadMessages(threadId, restoredCharacterId)),
    new RegExp(persistentAttachmentId),
    "重启后消息应恢复托管附件 URL",
  );
  assert.equal(runtime.fetchThread(threadId, restoredCharacterId).remoteId, threadId);
  const restoredMessages = runtime.loadThreadMessages(
    threadId,
    restoredCharacterId,
  ).messages;
  assert.equal(restoredMessages.length, 2);
  assert.deepEqual(restoredMessages[0], message);
  assert.deepEqual(runtime.fetchProviderConfig(providerConfig.id), providerConfig);
  assert.deepEqual(runtime.listProviderConfigs().providerConfigs, [providerConfig]);
  assert.deepEqual(runtime.fetchModelConfig(modelConfig.id), modelConfig);
  assert.deepEqual(runtime.fetchModelConfig(speechModelConfig.id), speechModelConfig);
  assert.deepEqual(runtime.listModelConfigs().modelConfigs, [
    modelConfig,
    speechModelConfig,
  ]);
  assert.deepEqual(runtime.fetchCharacter(updatedCharacter.id), updatedCharacter);
  assert.equal(
    runtime
      .listCharacters()
      .characters.find((candidate) => candidate.id === updatedCharacter.id)?.name,
    "已更新的测试角色",
  );
  assert.equal(runtime.getAppState().activeCharacter.id, restoredCharacterId);
  const initialLastMessageAt = runtime.fetchThread(
    threadId,
    restoredCharacterId,
  ).lastMessageAt;
  await new Promise((resolve) => setTimeout(resolve, 5));
  runtime.renameThread(threadId, restoredCharacterId, "不会改变消息排序");
  assert.equal(
    runtime.fetchThread(threadId, restoredCharacterId).lastMessageAt.getTime(),
    initialLastMessageAt.getTime(),
    "重命名不应改变最近消息时间",
  );

  const orderingThreadId = "newer-message-ordering-thread";
  runtime.initializeThread(orderingThreadId, restoredCharacterId);
  await new Promise((resolve) => setTimeout(resolve, 5));
  runtime.appendThreadMessage({
    threadId: orderingThreadId,
    characterId: restoredCharacterId,
    message: { ...message, id: "newer-message-ordering-message" },
    assetIds: [],
  });
  assert.equal(
    runtime.listThreads(restoredCharacterId).threads[0]?.remoteId,
    orderingThreadId,
    "会话应按最近消息活动排序",
  );
  await new Promise((resolve) => setTimeout(resolve, 5));
  runtime.renameThread(threadId, restoredCharacterId, "重命名仍不置顶");
  assert.equal(
    runtime.listThreads(restoredCharacterId).threads[0]?.remoteId,
    orderingThreadId,
    "旧会话重命名后不应抢占最近消息会话的位置",
  );
  runtime.deleteThread(orderingThreadId, restoredCharacterId);

  runtime.initializeThread(secondThreadId, secondCharacterId);
  assert.throws(() => runtime!.initializeThread(secondThreadId, restoredCharacterId, "chat", "full-access"));
  assert.equal(runtime.getThreadToolAccess(secondThreadId, secondCharacterId).mode, "request-approval");
  assert.deepEqual(
    runtime.listThreads(restoredCharacterId).threads.map((thread) => thread.remoteId),
    [threadId],
  );
  assert.deepEqual(
    runtime.listThreads(secondCharacterId).threads.map((thread) => thread.remoteId),
    [secondThreadId],
  );
  assert.equal(runtime.fetchThread(threadId, restoredCharacterId).kind, "chat");
  runtime.initializeThread("live-kind-test", restoredCharacterId, "live");
  runtime.assertAvatarBinding(threadId, restoredCharacterId);
  runtime.assertAvatarBinding("unpersisted-assistant-ui-thread", restoredCharacterId);
  assert.throws(() => runtime!.assertAvatarBinding(secondThreadId, restoredCharacterId), OperationRejected);
  assert.throws(() => runtime!.assertAvatarBinding("live-kind-test", restoredCharacterId), OperationRejected);
  runtime.renameThread("live-kind-test", restoredCharacterId, "自由修改的名称");
  runtime.setThreadStatus("live-kind-test", restoredCharacterId, "archived");
  assert.equal(runtime.fetchThread("live-kind-test", restoredCharacterId).kind, "live");
  const liveConfig = runtime.getLiveConfig();
  assert.equal(liveConfig.settings.replyIntervalSeconds, 15);
  assert.equal(liveConfig.settings.connectionMode, "official");
  assert.equal(liveConfig.webCredentialRef, null);
  runtime.setLiveCredentialRef("synthetic-official-reference");
  runtime.setLiveWebCredentialRef("synthetic-web-reference");
  assert.equal(runtime.getLiveConfig().credentialRef, "synthetic-official-reference");
  assert.equal(runtime.getLiveConfig().webCredentialRef, "synthetic-web-reference");
  runtime.saveLiveConfig({ ...liveConfig.settings, characterId: restoredCharacterId, idleSeconds: 90, backgroundId: "cloud-observatory" });
  assert.equal(runtime.getLiveConfig().settings.idleSeconds, 90);
  const liveDatabase = runtime;
  const firstLiveMessage = {
    threadId: "lazy-live-test", characterId: restoredCharacterId,
    message: { ...message, id: "lazy-live-first", parent_id: null }, assetIds: [],
  };
  assert.throws(() => liveDatabase.appendThreadMessage(firstLiveMessage), (error: unknown) => error instanceof OperationRejected && error.reasonCode === "resource-unavailable");
  assert.throws(() => liveDatabase.appendThreadMessage({ ...firstLiveMessage, assetIds: ["00000000-0000-4000-8000-000000000099"] }, "live"), /附件/);
  assert.throws(() => liveDatabase.fetchThread(firstLiveMessage.threadId, restoredCharacterId), (error: unknown) => error instanceof OperationRejected && error.reasonCode === "resource-unavailable", "Failed first writes must roll back thread initialization");
  liveDatabase.appendThreadMessage(firstLiveMessage, "live");
  liveDatabase.appendThreadMessage(firstLiveMessage, "live");
  assert.equal(liveDatabase.fetchThread(firstLiveMessage.threadId, restoredCharacterId).kind, "live");
  assert.equal(liveDatabase.loadThreadMessages(firstLiveMessage.threadId, restoredCharacterId).messages.length, 1);
  assert.throws(() => liveDatabase.appendThreadMessage({ ...firstLiveMessage, characterId: secondCharacterId }, "live"), (error: unknown) => error instanceof OperationRejected && error.reasonCode === "resource-unavailable");
  assert.throws(() => liveDatabase.appendThreadMessage({ ...firstLiveMessage, threadId }, "live"), /类型/);
  liveDatabase.deleteThread(firstLiveMessage.threadId, restoredCharacterId);
  assert.throws(() => liveDatabase.fetchThread("live-kind-test", secondCharacterId));
  runtime.deleteThread("live-kind-test", restoredCharacterId);
  assert.throws(
    () => runtime?.fetchThread(secondThreadId, restoredCharacterId),
    (error: unknown) => error instanceof OperationRejected && error.reasonCode === "resource-unavailable",
  );
  runtime.setActiveCharacter(secondCharacterId);
  runtime.close();
  runtime = openDatabase({
    userDataPath,
    appPath: process.cwd(),
    configValidator,
  });
  const restoredLiveConfig = runtime.getLiveConfig();
  assert.deepEqual(restoredLiveConfig.settings, { ...liveConfig.settings, characterId: restoredCharacterId, idleSeconds: 90, backgroundId: "cloud-observatory" }, "Live settings must survive restart");
  assert.equal(restoredLiveConfig.settings.idleSeconds, 90);
  assert.equal(restoredLiveConfig.settings.characterId, restoredCharacterId);
  assert.equal(restoredLiveConfig.credentialRef, "synthetic-official-reference");
  assert.equal(restoredLiveConfig.webCredentialRef, "synthetic-web-reference");
  assert.equal(restoredLiveConfig.douyinCredentialRef, null);
  assert.equal(restoredLiveConfig.settings.platform, "bilibili");
  runtime.setLiveDouyinCredentialRef("synthetic-douyin-reference");
  runtime.saveLiveConfig({ ...runtime.getLiveConfig().settings, connectionMode: "web", webRoomId: "101" });
  assert.equal(runtime.getLiveConfig().credentialRef, "synthetic-official-reference");
  assert.equal(runtime.getLiveConfig().webCredentialRef, "synthetic-web-reference");
  assert.equal(runtime.getLiveConfig().douyinCredentialRef, "synthetic-douyin-reference");
  runtime.saveLiveConfig({ ...runtime.getLiveConfig().settings, platform: "douyin", connectionMode: "web", webRoomId: "102" });
  assert.equal(runtime.getLiveConfig().settings.connectionMode, "web");
  assert.equal(runtime.getLiveConfig().settings.webRoomId, "102");
  assert.equal(runtime.getLiveConfig().webCredentialRef, "synthetic-web-reference");
  assert.equal(runtime.getLiveConfig().douyinCredentialRef, "synthetic-douyin-reference");
  runtime.setLiveDouyinCredentialRef(null);
  assert.equal(runtime.getLiveConfig().douyinCredentialRef, null);
  assert.equal(runtime.getLiveConfig().webCredentialRef, "synthetic-web-reference");
  assert.ok(!("fps" in restoredLiveConfig.settings) && !("videoBitrateKbps" in restoredLiveConfig.settings));
  assert.equal(runtime.getAppState().activeCharacter.id, secondCharacterId);
  runtime.setThreadStatus(threadId, restoredCharacterId, "archived");
  assert.equal(
    runtime.fetchThread(threadId, restoredCharacterId).status,
    "archived",
  );
  assert.deepEqual(
    runtime.listThreads(restoredCharacterId).threads.map((thread) => ({
      id: thread.remoteId,
      status: thread.status,
    })),
    [{ id: threadId, status: "archived" }],
  );
  assert.deepEqual(
    runtime.listThreads(secondCharacterId).threads.map((thread) => thread.remoteId),
    [secondThreadId],
  );
  runtime.close();
  runtime = openDatabase({
    userDataPath,
    appPath: process.cwd(),
    configValidator,
  });
  assert.equal(
    runtime.fetchThread(threadId, restoredCharacterId).status,
    "archived",
    "归档状态应跨重启恢复",
  );
  runtime.setThreadStatus(threadId, restoredCharacterId, "regular");
  assert.equal(
    runtime.fetchThread(threadId, restoredCharacterId).status,
    "regular",
  );

  const credentialReference = "safe-storage/12345678-1234-4123-8123-123456789abc";
  const providerWithCredential = runtime.setProviderCredentialReference(
    providerConfig.id,
    credentialReference,
  );
  assert.equal(providerWithCredential.credentialRef, credentialReference);

  const updatedModelConfig = runtime.updateModelConfig({
    id: modelConfig.id,
    modelType: "embeddingModel",
    modelId: "local-chat-updated",
    displayName: null,
    metadata: null,
    settings: null,
    enabled: false,
  });
  assert.equal(updatedModelConfig.providerConfigId, providerConfig.id);
  assert.equal(updatedModelConfig.modelType, "embeddingModel");
  assert.equal(updatedModelConfig.modelId, "local-chat-updated");
  assert.equal(updatedModelConfig.enabled, false);

  const updatedProviderConfig = runtime.updateProviderConfig({
    id: providerConfig.id,
    displayName: "已更新的兼容端点",
    baseUrl: providerConfig.baseUrl,
    settings: providerConfig.settings,
    enabled: false,
  });
  assert.equal(updatedProviderConfig.credentialRef, credentialReference);
  assert.equal(updatedProviderConfig.enabled, false);

  assert.deepEqual(
    runtime.deleteThread(threadId, restoredCharacterId),
    [persistentAttachmentId],
    "删除会话只应返回该会话引用过的附件",
  );
  assert.throws(
    () => runtime?.loadThreadMessages(threadId, restoredCharacterId),
    (error: unknown) => error instanceof OperationRejected && error.reasonCode === "resource-unavailable",
  );
  runtime.deleteProviderConfig(providerConfig.id);
  assert.deepEqual(runtime.listProviderConfigs().providerConfigs, []);
  assert.deepEqual(runtime.listModelConfigs().modelConfigs, []);
  assert.deepEqual(
    runtime.getAppSettings(),
    emptyAppSettings,
    "删除默认模型所属 Provider 后应由外键自动清空应用默认模型",
  );
  assert.equal(
    runtime.fetchCharacter(updatedCharacter.id).modelConfigId,
    modelConfig.id,
    "角色应保留已失效的模型引用，供 UI 显示不可用状态",
  );
  assert.equal(
    runtime.fetchCharacter(updatedCharacter.id).speechModelConfigId,
    speechModelConfig.id,
    "角色应保留已失效的声音模型引用，供 UI 显示不可用状态",
  );
  assert.equal(
    runtime.fetchCharacter(updatedCharacter.id).speechVoice,
    "not-in-catalog",
  );
  runtime.deleteThread(secondThreadId, secondCharacterId);
  runtime.close();
  runtime = undefined;

  const constrainedSqlite = new BetterSqlite3(join(userDataPath, "katarune.sqlite"));
  try {
    constrainedSqlite.pragma("foreign_keys = ON");
    assert.throws(
      () =>
        constrainedSqlite
          .prepare("DELETE FROM characters WHERE id = ?")
          .run(secondCharacterId),
      /FOREIGN KEY constraint failed/,
      "active_character_id must restrict deleting the selected character",
    );
    assert.throws(
      () =>
        constrainedSqlite
          .prepare("DELETE FROM assets WHERE id = ?")
          .run("00000000-0000-4000-8000-000000000002"),
      /FOREIGN KEY constraint failed/,
      "portrait_asset_id must restrict deleting an attached asset",
    );
    assert.deepEqual(constrainedSqlite.prepare("PRAGMA foreign_key_check").all(), []);
  } finally {
    constrainedSqlite.close();
  }

  assert.deepEqual(readdirSync(oldProfile).sort(), ["assets", "katarune.sqlite"]);
  assert.equal(readFileSync(join(oldProfile, "katarune.sqlite"), "utf8"), "old database");
  assert.equal(readFileSync(join(oldProfile, "assets", "portrait"), "utf8"), "old portrait");

  deletionRuntime = openDatabase({
    userDataPath: deletionUserDataPath,
    appPath: process.cwd(),
    configValidator,
  });
  const deletionDefault = deletionRuntime.getAppState().activeCharacter;
  assert.throws(
    () => deletionRuntime?.deleteCharacter(deletionDefault.id),
    /至少需要保留一个角色/,
  );
  assert.equal(
    deletionRuntime.getAppState().activeCharacter.id,
    deletionDefault.id,
    "拒绝删除唯一角色后应保持活动角色",
  );
  assert.equal(deletionRuntime.listCharacters().characters.length, 1);

  const createdCharacter = deletionRuntime.createCharacter({
    name: "未命名角色",
    modelConfigId: null,
    speechModelConfigId: null,
    speechVoice: null,
    systemPrompt: "",
  });
  assert.equal(createdCharacter.name, "未命名角色");
  assert.equal(createdCharacter.modelConfigId, null);
  assert.equal(createdCharacter.portraitAssetId, null);
  assert.equal(createdCharacter.systemPrompt, "");
  const secondCreatedCharacter = deletionRuntime.createCharacter({
    name: "未命名角色",
    modelConfigId: null,
    speechModelConfigId: null,
    speechVoice: null,
    systemPrompt: "",
  });
  assert.deepEqual(
    deletionRuntime.listCharacters().characters.map((character) => character.id),
    [deletionDefault.id, createdCharacter.id, secondCreatedCharacter.id],
    "快速连续创建仍应稳定追加到角色列表末尾",
  );

  const nonActiveThreadId = "non-active-character-thread";
  deletionRuntime.initializeThread(nonActiveThreadId, secondCreatedCharacter.id);
  deletionRuntime.appendThreadMessage({
    threadId: nonActiveThreadId,
    characterId: secondCreatedCharacter.id,
    message: { ...message, id: "non-active-character-message" },
    assetIds: [],
  });
  const nonActiveDelete = deletionRuntime.deleteCharacter(secondCreatedCharacter.id);
  assert.equal(nonActiveDelete.deletedThreadCount, 1);
  assert.equal(nonActiveDelete.replacementCharacter.id, createdCharacter.id);
  assert.equal(nonActiveDelete.activeCharacter.id, deletionDefault.id);
  assert.throws(
    () => deletionRuntime?.loadThreadMessages(nonActiveThreadId, secondCreatedCharacter.id),
    (error: unknown) => error instanceof OperationRejected && error.reasonCode === "resource-unavailable",
  );

  const regularDeleteThreadId = "active-character-regular-thread";
  const archivedDeleteThreadId = "active-character-archived-thread";
  deletionRuntime.initializeThread(regularDeleteThreadId, deletionDefault.id);
  deletionRuntime.initializeThread(archivedDeleteThreadId, deletionDefault.id);
  deletionRuntime.setThreadStatus(archivedDeleteThreadId, deletionDefault.id, "archived");
  deletionRuntime.appendThreadMessage({
    threadId: regularDeleteThreadId,
    characterId: deletionDefault.id,
    message: { ...message, id: "active-character-message" },
    assetIds: [],
  });
  const activeDelete = deletionRuntime.deleteCharacter(deletionDefault.id);
  assert.equal(activeDelete.deletedThreadCount, 2);
  assert.equal(activeDelete.replacementCharacter.id, createdCharacter.id);
  assert.equal(activeDelete.activeCharacter.id, createdCharacter.id);
  assert.equal(deletionRuntime.getAppState().activeCharacter.id, createdCharacter.id);
  assert.throws(() => deletionRuntime?.fetchCharacter(deletionDefault.id), /not found/);
  assert.throws(
    () => deletionRuntime?.loadThreadMessages(regularDeleteThreadId, deletionDefault.id),
    (error: unknown) => error instanceof OperationRejected && error.reasonCode === "resource-unavailable",
  );
  assert.equal(
    deletionRuntime.fetchAsset("00000000-0000-4000-8000-000000000002").id,
    "00000000-0000-4000-8000-000000000002",
    "删除角色后应保留其立绘资产记录",
  );
  deletionRuntime.close();
  deletionRuntime = undefined;
  const deletionSqlite = new BetterSqlite3(
    join(deletionUserDataPath, "katarune.sqlite"),
    { readonly: true },
  );
  try {
    const deletedMessageCount = deletionSqlite
      .prepare<[string, string], { count: number }>(
        "SELECT COUNT(*) AS count FROM messages WHERE id IN (?, ?)",
      )
      .get("non-active-character-message", "active-character-message");
    assert.equal(
      deletedMessageCount?.count,
      0,
      "删除角色时线程消息应通过外键级联清理",
    );
    assert.deepEqual(deletionSqlite.prepare("PRAGMA foreign_key_check").all(), []);
  } finally {
    deletionSqlite.close();
  }

  await runMemoryIntegration();
  console.log(
    "SQLite thread, message, Provider/model/character config, and isolated storage restart passed.",
  );
} finally {
  runtime?.close();
  deletionRuntime?.close();
  rmSync(root, { recursive: true, force: true });
  rmSync(deletionUserDataPath, { recursive: true, force: true });
}

import { usesOfficialFishAudio } from "../../shared/providers";
import type { DiscoveredModelList, ProviderConfig } from "../../shared/ipc";
import type { DatabaseRuntime } from "../database/database";
import { inspectModelForPersistence } from "./modelInspection";
import { getProviderDefinition } from "./providerDefinitions";

// Only the provider's inventory can be imported automatically. A public catalog
// fallback does not establish which models this account can actually access.
export async function importDiscoveredModels(
  database: Pick<DatabaseRuntime, "listModelConfigs" | "createModelConfig" | "deleteModelConfig">,
  provider: ProviderConfig,
  apiKey: string | undefined,
  discovery: DiscoveredModelList,
): Promise<DiscoveredModelList> {
  if (discovery.source !== "provider") return discovery;
  // Do not re-import retired models from the built-in fallback after a failed refresh.
  if (provider.providerType === "fish-audio" && discovery.warning !== null) return discovery;
  const saved = database.listModelConfigs().modelConfigs
    .filter(model => model.providerConfigId === provider.id);
  const existing = new Set(saved.map(model => model.modelId));
  // Only a complete, live Fish Audio inventory is authoritative for the default endpoint.
  if (
    usesOfficialFishAudio(provider) &&
    discovery.models.length > 0 &&
    discovery.models.every(model => model.modelType === "speechModel")
  ) {
    const listed = new Set(discovery.models.map(model => model.id));
    for (const model of saved) {
      if (model.modelType === "speechModel" && !listed.has(model.modelId)) {
        database.deleteModelConfig(model.id);
      }
    }
  }
  let failed = 0;
  for (const model of discovery.models) {
    if (model.modelType === null || existing.has(model.id)) continue;
    try {
      const inspected = await inspectModelForPersistence({
        provider,
        definition: getProviderDefinition(provider.providerType),
        apiKey,
        modelId: model.id,
        modelTypeHint: model.modelType,
        allowInspectionFallback: true,
        discoveredModels: discovery.models,
      });
      database.createModelConfig({
        providerConfigId: provider.id,
        modelId: model.id,
        modelType: inspected.modelType,
        displayName: model.displayName ?? inspected.suggestedDisplayName,
        metadata: inspected.metadata,
        settings: inspected.suggestedSettings,
        enabled: true,
      });
      existing.add(model.id);
    } catch {
      failed += 1;
    }
  }
  return failed === 0 ? discovery : {
    ...discovery,
    warning: [discovery.warning, `${failed} 个模型未能自动添加，可重试或手动添加。`].filter(Boolean).join(" ").slice(0, 1000),
  };
}

# Katarune Agent Guide

Katarune 是桌面数字伙伴应用（长期愿景是与人共同生活、感知和探索世界的数字生命），由 Electron + React 宿主与独立 Unity 角色运行时组成。

## 代码与文档入口

| 路径 | 说明 |
| --- | --- |
| `src/main/` | 可信主进程：模型调用、工具、SQLite、资产、凭据与桌面控制 |
| `src/preload/` | 最小 IPC 桥接 |
| `src/renderer/` | React、assistant-ui 与桌面界面 |
| `src/shared/` | 跨进程契约与 Zod Schema（IPC 入口 `src/shared/ipc.ts`） |
| `unity/KataruneAvatar/` | 独立 Unity 角色运行时（渲染、动作、语音与字幕时钟） |
| `tests/`、`scripts/` | 测试、开发与构建脚本 |
| `docs/` | 按需查阅：[设计风格](docs/设计风格.md)、[系统架构](docs/系统架构.md)、[角色包规范](docs/角色包规范.md)、[开发指南](docs/开发指南.md) |

## 必须遵守的规则

- **聚焦范围，保护改动**：先看 `git status`，不回滚或覆盖用户已有修改；只实现当前授权的目标，不顺带扩建无关功能、脚手架、测试或文档。
- **安全边界**：密钥、文件系统、数据库和高权限工具留在 `main`；`renderer` 仅通过 `preload` 提交意图，不信任其提交的权限或归属；外部输入与 IPC 用共享 Zod Schema 校验。不将密钥、个人数据、真实供应商响应或本机绝对路径写入源码、测试或日志。
- **复用优先**：AI SDK 负责模型、工具与流式输出，assistant-ui 负责聊天 Runtime，Unity 负责角色加载、动作与播放时钟；只做薄适配，不建平行 Runtime 或无真实需求的兼容层。
- **按需使用 Skills**：涉及 AI SDK、assistant-ui 或 Unity 任务时，读取 `.agents/skills/` 下对应 Skill，并以实际 `package.json`、锁文件和 Unity 工程配置为准。
- **Unity 限制**：改动 Unity 前先核对 `unity/KataruneAvatar/ProjectSettings/ProjectVersion.txt` 与 `Packages/manifest.json`；**禁止使用 Unity CLI 的 `eval` / `eval_file`**（需要 C# 时写正常编译的 Editor 脚本）。
- **克制验证与文档**：按变更风险执行必要验证（常用 `npm run typecheck`、`npm test`、`npm run build`），未经授权不运行可能产生费用的 `test:ai:*`。仅在产品或架构事实明确变化时简短更新对应文档，不堆砌实现细节、调校数值或过程流水账。

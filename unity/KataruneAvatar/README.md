# Katarune Avatar Runtime

独立 Unity 角色运行时，负责 VRM、动作、表情、音频、口型、字幕与原生角色窗口。聊天、模型调用、语音服务和产品控件由 Electron 提供。

Unity 版本和包依赖以 `ProjectSettings/ProjectVersion.txt` 与 `Packages/manifest.json` 为准。工程当前使用 `6000.3.27f2`。禁止使用 CLI 的 `eval` 和 `eval_file`。

## Build

默认 VRM 1.0 模型随仓库保存在 `../../resources/characters/default-package/avatar/model.vrm`，Editor 预览和构建前待机烘焙直接读取该文件。Player 不复制默认包；Electron 从角色包目录提供资源，发行时由 Electron 携带。独立 Player 需显式传入 `--vrm` 或由宿主提供角色包描述。第三方素材仍遵循各自许可。

在仓库根目录执行 `npm run build:avatar:dev` 生成开发 Player，输出到 `Builds/Windows-v1/`。发行版使用 `npm run build:avatar`，在隔离工程构建并输出到 `build/release/avatar/`。详见[开发指南](../../docs/开发指南.md)。

## Run

在仓库根目录运行 `npm run dev`，从聊天界面连接桌宠。Electron 启动 Player，并加载当前聊天角色绑定的角色包；停止桌宠或退出 Electron 会关闭它启动的 Player。

独立模型预览：

```powershell
./Builds/Windows-v1/KataruneAvatar.exe -force-d3d11 -force-d3d11-bitblt-model --vrm "C:/path/to/avatar.vrm"
```

`--opaque-window` 用于不透明背景调试，`--soft-outline` 指定柔和描边。模型只接受 VRM 1.0，不在运行时转换旧格式。

默认角色包包含公共人体待机、待机变化和系统／自定义动作；模型、动作与图片一起由角色包管理。包格式与导入边界见[角色包格式](../../docs/角色包规范.md)。窗口、鼠标、字幕、跨屏和重置规则见[桌面交互设计](../../docs/系统架构.md)。

## 动作开发

角色包支持 VRMA 和 Unity 原生 Humanoid AssetBundle（`.bundle`）。角色包中的每个动画 Bundle 只包含一个片段，制作命令见[角色包格式](../../docs/角色包规范.md)。下列动作库入口也供独立 Player 开发使用。

1. 将转换完成的 Humanoid `.anim` 导入 `Assets/KataruneLocal/Motions/Baked/`。
2. 在 Project 窗口选中 Clip 或动作库，执行 `Katarune → 动作 → 导出角色动作包（.bundle）`。
3. 将生成的 `MotionPacks/*.bundle` 复制到开发 Player 旁的 `MotionPacks/`，重启加载。不要复制 `.meta` 或构建用 `.manifest`。

定义保存在 `Assets/KataruneLocal/MotionPacks/*.asset`；保留 `.meta` 和稳定 ID，替换时删除旧包，避免重复身份。也可通过 `--motion-packs "C:/path/to/packs"` 指定目录。

资源包受 Unity 版本、Windows x64 平台与格式版本约束，升级后需重打包；只安装可信来源的包，AssetBundle 不是恶意资源沙箱。过渡、通道所有权与播放机制见[角色行为与动画系统](../../docs/系统架构.md)，不另建播放器。

## Test

```powershell
unity test . --mode EditMode --output ./Logs/editmode-results.xml --editor-version 6000.3.27f2
unity test . --mode PlayMode --output ./Logs/playmode-results.xml --editor-version 6000.3.27f2
```

构建开发 Player 后，在仓库根目录运行 `npm run test:avatar-packages` 检查实际角色包加载；其他 Player、语音和校准入口见[工程规范](../../docs/开发指南.md#语音直播与诊断验证)。部分本机模型烟测需要 `KATARUNE_TEST_VRM_PATH`，缺少资源时会跳过，须如实报告。

自动测试、真实 Player/供应商联调与使用者验收分别记录。

# Repository Layout / 仓库目录架构（v3.0 · .NET 8.0）

遵循第一性原理：**5 个职责清晰的一级目录，零死代码、零重复脚本、零提交二进制依赖**。

```text
DaFeiYi.sln                     .NET 8.0 解决方案入口
Directory.Build.props           全局 C# 12 与版本号配置
src/                            核心源码（严格 5 层单向依赖）
  DaFeiYi.Core/                 纯领域模型、双语/润色/字体/PDF自愈/Diff 引擎与交互策略（net8.0）
  DaFeiYi.Storage/              DPAPI 加密原子存储（兼容 v1/v2 用户数据）
  DaFeiYi.Providers/            DeepSeek API 推理+正文流 + 官网桥接 + GitHub 版本检查
  DaFeiYi.Platform/             Win32 快捷键/UIA/无痕回写替换、系统原生 OCR、离线朗读
  DaFeiYi.Desktop/              WPF 插件客户端（Companion / Rendering / Themes / Views）
tests/
  DaFeiYi.Tests/                独立静音离屏 xUnit 测试集（永不打入发行包）
Assets/                         运行时素材（仅保留实际引用的纯透明资源与动画）
  Reading/                      大肥鱼透明立绘与扒窗探头精灵表
  Whale/                        桌面大肥鱼动画精灵表、manifest.json 与素材许可
docs/                           面向用户与开发者的现行文档与展示图
scripts/                        唯一运维脚本目录
  build.ps1                     构建（支持 -Test）
  test.ps1                      一键运行静音自动化测试
  package.ps1                   生成带 SHA-256 清单的发行包
  assets/                       图标与动画素材校验工具
  install/                      安装、事务更新与 Defender 安全修复脚本
```

## 常用命令 / Build, Test & Package

```powershell
.\scripts\test.ps1
.\scripts\build.ps1 -Test -OutputDirectory .\outputs\build
.\scripts\package.ps1 -Test -OutputDirectory .\outputs\release-v3.0.0
```

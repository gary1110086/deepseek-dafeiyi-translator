# Repository layout / 仓库目录（v2.0 · .NET 8.0）

```text
DaFeiYi.sln                     .NET 8.0 Solution / 解决方案
Directory.Build.props           Unified C# 12 / version settings / 全局构建属性
src/
  DaFeiYi.Core/                 Pure domain models, prompts, bilingual & policies (net8.0)
  DaFeiYi.Storage/              DPAPI encrypted atomic stores (v1/v2 lossless compat)
  DaFeiYi.Providers/            DeepSeek API (SSE) + website bridge scripts & release check
  DaFeiYi.Platform/             Win32 hotkeys/UIA/copy-guard, Windows native OCR, offline TTS
  DaFeiYi.Desktop/              .NET 8 WPF app (Paper/Ink XAML themes, views, math, companion)
tests/
  DaFeiYi.Core.Tests/           Independent xUnit test suite (never packaged in release)
Assets/                         Whale animations, reading artwork, app icon
scripts/                        build.ps1, package.ps1, verify.ps1, install/update-install.ps1
```

## Build, Test & Package / 构建、测试与打包

```powershell
.\build.ps1 -Test -OutputDirectory .\outputs\build-v2
.\scripts\package.ps1 -Test -OutputDirectory .\outputs\release-v2.0.0
```

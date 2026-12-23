# Repository layout / 仓库目录

```text
src/DaFeiYi/   Application source, grouped by feature / 按功能分类的程序源码
tests/         Self tests, UI, integration and manual live checks / 分类测试
scripts/       Build, package, install and asset tools / 构建、打包、安装和资源工具
Assets/        Whale artwork and reading resources / 肥鱼及阅读资源
Libraries/     Bundled third-party dependencies and notices / 第三方依赖及声明
docs/          User guides, screenshots and development notes / 使用指南与开发记录
.github/       GitHub issue templates / GitHub 问题模板
build.ps1      Compatible build entry point / 原有构建命令入口
verify.ps1     Compatible verification entry point / 原有验证命令入口
```

Source modules / 源码模块：App, Capture, Companion, Core, Platform, Reading, Rendering, Speech, Terms, Translation, UI, Website

`src/DaFeiYi/app.config`, `app.manifest` and `app.ico` hold Windows application configuration, DPI/access settings and the application icon. Source filenames and the `LightTranslate` namespace are retained. The Windows package keeps its existing executable, Assets and Libraries layout.

程序配置、Windows 清单和图标位于 `src/DaFeiYi/`。文件分类不改变命名空间或程序的发行包布局。根目录保留 README、许可证、安全说明、依赖声明和两个兼容入口。

## Build and package / 构建与打包

Run from the repository root on Windows with .NET Framework 4.8:

```powershell
.\build.ps1 -Test -OutputDirectory .\outputs\build
.\scripts\package.ps1 -OutputDirectory .\outputs\release-package
```

`package.ps1` builds a fresh package, adds installers and licensing files, and writes a SHA-256 manifest. Its output directory must be new or empty. It copies an explicit set of program files; test reports, local settings, keys, browser profiles and history are excluded.

`package.ps1` 生成完整发行目录及文件校验清单，不直接上传。输出目录必须新建或为空；只复制指定程序文件，不包含测试报告、个人配置、Key、浏览器登录或历史。安装工具源码位于 `scripts/install/`，打包后仍放在发行目录根部。

## Tests / 测试

- `tests/SelfTest/`: `--self-test`; deterministic checks plus local HTTP/Windows integration checks.
- `tests/UI/`: WPF controls and native window interactions; run on an interactive Windows desktop.
- `tests/Integration/`: update, runtime, website bridge and process integration fixtures.
- `tests/ManualLive/`: explicitly requested real-service checks; excluded from automatic verification.

Release builds (`.\build.ps1` / `.\scripts\package.ps1`) compile only `src/DaFeiYi/` into `轻译.exe` without `tests/` or `SendInput`-based UI test harnesses. Passing `-Test` or `-IncludeTests` defines `INCLUDE_TESTS` and compiles `tests/` into an isolated test binary; `package.ps1 -Test` runs tests in a temporary directory before packaging a clean release executable.

默认发布构建（`.\build.ps1` / `.\scripts\package.ps1`）仅编译 `src/DaFeiYi/`，不将 `tests/` 及测试输入桩打入发行版 `轻译.exe`。传入 `-Test` 或 `-IncludeTests` 时才编译 `tests/` 并进入隔离测试；`package.ps1 -Test` 会先在临时目录执行自检，再输出纯净发布包。完整本机检查仍可运行 `verify.ps1`，UI 检查需要可交互 Windows 桌面。

## Repair an existing installation / 修复现有安装

若主程序被隔离而无法启动，先检查 Windows 安全中心的保护历史。仓库提供可审核的本机恢复入口：

```powershell
.\scripts\diagnostics\repair-install.ps1 -PackageDirectory .\outputs\recovery-v1.2.2-20261022 -StartWithWindows
```

将 `PackageDirectory` 换成已经核对来源、完整解压的发行目录。`StartWithWindows` 仅在希望恢复开机启动时使用；`NoLaunch` 可在安装校验后暂不启动。

恢复入口要求 Defender 和实时保护开启，先扫描发行目录，校验清单后执行事务安装，再扫描安装目录，核对个人数据并恢复快捷方式。扫描有检测或出错就停止，不添加排除、不允许威胁、不改 Defender 设置。报告和原有数据文件的本地备份默认保存在 `%LOCALAPPDATA%\LightTranslateRecovery\`，包含个人数据，应保留在本机。

底层 `update-install.ps1 -Repair` 允许在原安装清单有效的前提下恢复缺失的 EXE；普通更新仍要求原程序存在。这个底层选项本身不执行杀毒扫描，实际恢复请使用上面的入口。安装完成后逐一校验发行文件，失败则进入既有回滚流程。重新扫描未发现威胁不等于微软已确认误报；持续拦截应走[微软样本分析流程](https://learn.microsoft.com/en-us/defender-endpoint/defender-endpoint-false-positives-negatives)。

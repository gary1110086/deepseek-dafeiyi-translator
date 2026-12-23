# 隐藏的最大化结果窗口无法重开

2026-10-11，本机修复；保留此前划词追问历史功能，沿用版本 1.2.1，未发布公共发行版。

用户提供的异常发生在托盘 OpenResult → RestoreRecent → Show：WPF 不允许以 ShowActivated=false 显示隐藏的 Maximized 窗口。此前测试只覆盖普通窗口的历史恢复，遗漏了最大化后隐藏的场景。

新增回归先复现与用户相同的异常，再验证最大化/隐藏/恢复、最小化/隐藏/恢复，并保留追问内容。实际托盘复查还发现原生最大化标记可能与 WPF WindowState 不一致：仅重置 WPF 属性仍可能以异常宽度打开。扩展回归用 UI Automation 原生最大化操作复现这个问题。

最终修改：隐藏窗口显示前恢复 WPF Normal 状态，显示后检查原生最大化/最小化标记，必要时用 SW_SHOWNOACTIVATE 恢复普通位置，避免抢焦点；最大化/最小化期间跳过普通窗口的边界裁剪。Windows 行为参考 [ShowWindow 官方说明](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-showwindow)。

最终检查与安装证据位于 outputs/history-window-fix：

- build/self-test.txt：存储、加密、传输等自检。
- final-window/window-test.txt：窗口状态及焦点生命周期回归。
- final-ui/ui-test.txt：浮窗及完整追问历史重开。
- installed-verification.json：安装文件与个人数据保护检查。
- installed-ui-check.json：真实安装程序的托盘打开及原生最大化后隐藏、重开验证。

通过托盘正常退出后更新。用户数据文件不进入修复包；安装前后对已有设置、历史、阅读对话和登录文件进行哈希比对。原始粘贴报错保留在用户附件目录，未加入源码或公开发布文件。

最终结果：自检 100/0，窗口回归 8/0，完整浮窗 45/0，共 153 passed、0 failed。真实安装程序也通过「托盘打开 → 原生最大化 → 关闭隐藏 → 再从托盘打开」检查，重新打开时原生状态为 Normal。130 个安装文件逐项匹配清单；设置、历史、阅读对话、登录文件在更新前后哈希相同，最终进程 Responding 为 true。修复包：outputs/history-window-fix/DaFeiYi-Windows-x64-v1.2.1-history-window-fix.zip。

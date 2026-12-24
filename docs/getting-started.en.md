# DaFeiYi v3.1 · Quick Start

[简体中文](getting-started.md) | **English** · [Back to README](../README.en.md)

## 1. Install & Connect

1. Download and extract `DaFeiYi-Windows-x64-v3.1.0.zip` from the [latest release](https://github.com/gary1110086/deepseek-dafeiyi-translator/releases/latest).
2. Double-click **`大肥译.exe`** directly — toggle **Launch at Windows startup**, **Desktop shortcut**, and **Start Menu shortcut** anytime inside **Settings → Trigger & Companion**. Upgrading preserves all DPAPI-encrypted settings, keys, website sessions, history, saved terms, and reading topics.
3. Open **Settings → Connection & Models** (all changes apply and save automatically):
   - **API**: Enter your API key and model, then click **Test Connection**.
   - **DeepSeek Website Account**: Sign in inside the built-in WebView2 window and return to the popup.
   - Click **Try Selection Demo** at the bottom-left to explore offline first.

## 2. Core Workflows

| Workflow | Action | Result |
|---|---|---|
| **Paper Reading** | Select text in a PDF, browser, or editor → click Translate / Explain | Auto-heals PDF wraps & hyphens; renders vector LaTeX — **click any equation to copy raw LaTeX** |
| **Web Search & Agents** | Right-click **Explain** on the capsule, use the card strategy pill, or press `Ctrl+Shift+S` / `Ctrl+Shift+A` | Live web + arXiv/OpenAlex search with clickable citation chips, or dispatch to built-in specialists, local CLI (`codex`/`claude`), or HTTP agents |
| **Polish & Replace Loop** | Select text → click Polish (right-click for style) → toggle **Diff** → press `Ctrl+Enter` | Inspect exact word-level red/green edits, then replace in-place while preserving your clipboard |
| **Live Reasoning** | Enable **Deep Thinking** in Settings or the `⋯` model menu | Watch live reasoning stream in a collapsible card that folds automatically once the answer starts |
| **Living Whale Entry** | **Drag & drop** an image or text onto the whale, or **double-click** her | Instant analysis on drop; double-click opens Quick Compose with no prior selection needed |

## 3. Appearance & Shortcuts

- Click **`Aa`** in the floating card to switch skins (**Ocean Whale / Paper / Ink**), fonts (curated + all Windows fonts), font size (12–24 px), line spacing, and card decoration (**Peek / Cutout / Wave / Minimalist**) live.
- Shortcuts: `Ctrl+Alt+D` (selection), `Ctrl+Alt+V` (clipboard), `Ctrl+Alt+S` (screen OCR & formula/chart crop), `Ctrl+1/2/3` (modes), `Ctrl+Shift+D` (Diff), `Ctrl+Enter` (replace in place), `Ctrl+P` (pin), `Ctrl+E` (expand).

## 4. Troubleshooting

- **App doesn't expose selection**: Add the process name (e.g. `Obsidian`, `Acrobat`) to Copy Fallback in Settings, or use `Ctrl+Alt+V` / `Ctrl+Alt+S`.
- **Hotkey conflict**: DaFeiYi silently falls back to an available shortcut and displays the active mapping in Settings.
- **Need help?** Open an issue at [GitHub Issues](https://github.com/gary1110086/deepseek-dafeiyi-translator/issues/new/choose). Never attach API keys, session files, or private screenshots.

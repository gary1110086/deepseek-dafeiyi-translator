<div align="center">

# DaFeiYi · 大肥译 🐳

**A Native .NET 8 Windows Floating Translator, Academic Reader & Living Whale Companion**

[![Release](https://img.shields.io/badge/Version-v3.1.0-157FA4?style=flat-square)](https://github.com/gary1110086/deepseek-dafeiyi-translator/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=flat-square)](#quick-start)
[![Runtime](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4?style=flat-square)](#build--test-from-source)
[![License](https://img.shields.io/badge/License-MIT-1C8A68?style=flat-square)](LICENSE)

[简体中文](README.md) · **English** · [日本語](README.ja.md)

[**Download for Windows**](https://github.com/gary1110086/deepseek-dafeiyi-translator/releases/latest) · [**Quick Start**](docs/getting-started.en.md) · [**Architecture**](docs/repository-layout.md) · [**Report an Issue**](https://github.com/gary1110086/deepseek-dafeiyi-translator/issues/new/choose)

</div>

---

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/images/v3-reading-ocean.png" alt="Ocean Whale skin with PDF line-break healing, collapsed reasoning drawer, and clickable LaTeX" />
      <br /><sub><b>Ocean Whale · Academic Reading</b> (PDF De-hyphenation · Live Reasoning · Click-to-Copy LaTeX)</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/images/v3-polish-diff.png" alt="Polish word-level diff view and one-click replace in place" />
      <br /><sub><b>Write-Replace Loop · Inline Diff</b> (Semantic Red/Green Diff · <code>Ctrl+Enter</code> Replace-in-Place)</sub>
    </td>
  </tr>
</table>

## ✨ What's New in v3.1

### 0. Web-Grounded Explain & Multi-Agent Dispatch (New in v3.1)
- **3 Explain Strategies in One Click**: Switch between **⚡ Fast Explain**, **🌐 Web-Grounded Explain** (live web + arXiv/OpenAlex academic papers + SSRF-guarded webpage reader), and **🤖 Agent Dispatch** from the card pill, footer upgrade button, or right-clicking **Explain** on the selection capsule.
- **Zero-Config Search + Native DeepSeek Web Search**: Runs OpenAI/DeepSeek function-calling loops in API mode (with automatic RAG fallback for endpoints without `tools`), supports zero-key web/academic search plus optional DPAPI-encrypted Tavily / Brave / SearXNG, and unlocks native **Web Search** in DeepSeek Website mode.
- **Built-in Specialists + External CLI / HTTP Agents**: Ships with 3 built-in specialist agents (Scholar Research / Derivation & Math / Code Debugging), auto-detects local CLIs on `PATH` (`codex`, `claude`, `gemini`, `agy`) launched safely via `ArgumentList` + UTF-8 `stdin`, and supports custom OpenAI-compatible HTTP endpoints (e.g., Ollama / Perplexity).
- **Humane Research Layout**: Collapsible live activity & reasoning drawer, structured TL;DR callout with `[1][2]` citations, and an interactive clickable **Reference Sources** chip shelf preserved in History.

<table>
  <tr>
    <td width="47%" align="center">
      <img src="docs/images/v3.1-explain-ocean.png" alt="v3.1 Web-Grounded Explain with live activity drawer and clickable source chips" />
      <br /><sub><b>v3.1 Web-Grounded Explain</b> (Activity Drawer · Structured TL;DR · Clickable Citation Chips)</sub>
    </td>
    <td width="53%" align="center">
      <img src="docs/images/v3.1-settings-agent-ocean.png" alt="Settings center Search & Agent orchestration tab" />
      <br /><sub><b>Search &amp; Agent Hub</b> (Zero-Config Web/Academic Search · Local CLI Auto-Discovery)</sub>
    </td>
  </tr>
</table>

### 1. Complete Write-Replace Loop: Word-Level Diff + In-Place Replacement
- **Smart ZH ↔ EN & Original-Language Polish**: Automatically detects source language for two-way translation, or rewrites text in its original language (`Academic / Natural / Concise / Polite`).
- **Semantic Inline Diff (`Ctrl+Shift+D`)**: Toggle **Diff** in Polish mode to inspect every deletion and improvement with crisp red/emerald highlights before accepting.
- **One-Click Replace in Place (`Ctrl+Enter`)**: Safely refocuses your original editor, pastes the polished/translated result cleanly, and **restores your previous clipboard** automatically.

### 2. Academic Reading Trio
- **Automatic PDF Line-Break Healing**: Silently stitches broken two-column PDF wraps and hyphenated words (`algo-\nrithm` → `algorithm`) while preserving paragraphs, bullet lists, tables, and code blocks. Click the **已缝合** pill anytime to toggle raw text.
- **Native Vector LaTeX — Click to Copy**: Renders Markdown tables, code, and crisp vector math locally. **Click any inline or display equation to copy clean `$...$` / `$$...$$` LaTeX** straight into Overleaf, Typora, or Obsidian.
- **Live Streaming Reasoning Drawer**: Streams `reasoning_content` (API) and `THINK` fragments (DeepSeek Web) in real time inside a collapsible drawer that auto-collapses the moment the final answer begins.

### 3. Living Desktop Whale & Craft Typography
- **Drag-and-Drop Feeding**: Drag any screenshot, paper figure, or text snippet directly onto the desktop whale to analyze or translate immediately.
- **Double-Click Quick Compose**: Double-click the whale to open an instant compose box — type directly without highlighting anything elsewhere.
- **3 Signature Skins & Live Typography**: Switch live between **Ocean Whale**, **Warm Paper**, and **Deep Ink** (or follow Windows theme), choose curated or any installed Windows font (12–24 px, line spacing), and pick from 4 card decorations (**Window-Peeking Whale / Pure-Alpha Cutout / Ocean Wave / Minimalist**) with instant auto-save.

<table>
  <tr>
    <td width="46%" align="center">
      <img src="docs/images/v3-ink-night.png" alt="Ink dark theme with Chinese diff view and peeking whale" />
      <br /><sub><b>Deep Ink Dark Mode</b> (Night Reading · CJK Diff · Window-Peeking Whale)</sub>
    </td>
    <td width="54%" align="center">
      <img src="docs/images/v3-settings.png" alt="Settings center with live typography preview and auto release check" />
      <br /><sub><b>Settings Center</b> (Live Typography Preview · Instant Auto-Apply · GitHub Version Check)</sub>
    </td>
  </tr>
</table>

---

## 🐳 Desktop Whale Companion

Head pats, token snacks, drag-and-drop feeding, double-click quick compose, and smooth edge peeking on either side of the screen (all local, zero API usage):

<table>
  <tr>
    <td width="52%" align="center">
      <img src="docs/images/pet-interactions.png" alt="Whale idle, head pat, and token snack animations" />
      <br /><sub>Head Pat · Poke · Token Snack · Drag-and-Drop Feed</sub>
    </td>
    <td width="48%" align="center">
      <img src="docs/images/edge-peek.gif" alt="Continuous edge peek animation on right screen edge" />
      <br /><sub>Auto-Hide & Smooth Peek Along Screen Edges</sub>
    </td>
  </tr>
</table>

---

## 🚀 Quick Start

1. Download and extract `DaFeiYi-Windows-x64-v3.1.0.zip` from the [latest release](https://github.com/gary1110086/deepseek-dafeiyi-translator/releases/latest).
2. Double-click **`大肥译.exe`** to launch directly — toggle **Launch at Windows startup**, **Desktop shortcut**, and **Start Menu shortcut** anytime inside **Settings → Trigger & Companion**.
3. Open **Settings → Connection & Models** to add your API key or sign in to DeepSeek inside the built-in window. Want to test locally first? Click **Try Selection Demo** in Settings.

> **Requirements**: Windows 10/11 x64 with [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (plus Edge WebView2 Runtime for website mode). Zero Electron, Python, or Node.js overhead.

### Shortcuts

| Shortcut | Action |
|---|---|
| `Ctrl + Alt + D` | Translate current selection (silent fallback if occupied) |
| `Ctrl + Alt + V` | Translate clipboard text |
| `Ctrl + Alt + S` | Screen OCR / crop formulas & charts |
| `Ctrl + 1 / 2 / 3` | Switch between Translate / Explain / Polish |
| `Ctrl + D` | Cycle translation direction (`ZH↔EN / →EN / →ZH`) |
| `Ctrl + Shift + D` | Toggle inline word-level Diff in Polish mode |
| `Ctrl + Shift + S` / `Ctrl + Shift + A` | Re-run Explain with Web Search / active Agent |
| `Ctrl + Enter` | One-click replace original selection (restores clipboard) |
| `Ctrl + P` / `Ctrl + E` | Pin window / toggle expanded reading view |
| `Esc` | Dismiss popup or popover |

---

## 🔒 Privacy & Local Security

- **Zero bundled credentials**: Release packages never contain developer keys, sessions, or history.
- **Windows DPAPI encryption**: API keys, website sessions, 30-turn history, saved terms, and reading topics stay locally in `%LOCALAPPDATA%\LightTranslate\` encrypted for the current Windows user and are preserved untouched across upgrades.
- **Offline OCR & TTS**: Screen text recognition and read-aloud run completely locally.

---

## 🛠️ Build & Test from Source

Clean 5-layer unidirectional .NET 8 WPF architecture (see [docs/repository-layout.md](docs/repository-layout.md)):

```powershell
# Build Release
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1

# Run all silent offscreen xUnit tests (zero screen flash, no API key needed)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1

# Package verified ZIP-ready output with SHA-256 manifest
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1 -OutputDirectory .\outputs\release-v3.1.0 -Test
```

---

## 📄 License & Acknowledgments

- Source code is licensed under [MIT](LICENSE). Third-party libraries, fonts, and visual assets retain their respective licenses; see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and [Assets/Whale/ASSET_LICENSE.md](Assets/Whale/ASSET_LICENSE.md).
- Desktop whale animations were inspired by **DeepSeek Harness's dafeiyu desktop-pet plugin** and use [dsh-pet](https://github.com/PC2005-cloud/dsh-pet) assets. Unofficial independent project with no affiliation with DeepSeek.

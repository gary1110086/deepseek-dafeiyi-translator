<div align="center">

# DaFeiYi · 大肥译 🐳

**論文精読・バイリンガル執筆・デスクトップのクジラ相棒を備えた Windows ネイティブ .NET 8 翻訳プラグイン**

[![Release](https://img.shields.io/badge/Version-v3.1.0-157FA4?style=flat-square)](https://github.com/gary1110086/deepseek-dafeiyi-translator/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=flat-square)](#使い始める)
[![Runtime](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4?style=flat-square)](#ソースからビルドテスト)
[![License](https://img.shields.io/badge/License-MIT-1C8A68?style=flat-square)](LICENSE)

[简体中文](README.md) · [English](README.en.md) · **日本語**

[**Windows 版をダウンロード**](https://github.com/gary1110086/deepseek-dafeiyi-translator/releases/latest) · [**クイックスタート**](docs/getting-started.en.md) · [**アーキテクチャ**](docs/repository-layout.md) · [**問題を報告**](https://github.com/gary1110086/deepseek-dafeiyi-translator/issues/new/choose)

</div>

---

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/images/v3-reading-ocean.png" alt="Ocean スキン・PDF改行修復・思考ストリーム・クリックでLaTeXコピー" />
      <br /><sub><b>学術精読</b>（PDF 改行修復・思考過程折りたたみ・クリックで LaTeX コピー）</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/images/v3-polish-diff.png" alt="推敲インライン Diff 表示とワンクリック置換" />
      <br /><sub><b>推敲 Diff & ワンクリック置換</b>（変更箇所ハイライト・<code>Ctrl+Enter</code> で元のアプリに置換）</sub>
    </td>
  </tr>
</table>

## ✨ v3.1 の主な新機能

0. **「解説」モードの Web 検索連携 & マルチ Agent 呼び出し（v3.1 新機能）**：**速解 / Web 検索解説 / Agent 連携**をワンクリック切替。API モードではゼロ設定の Web + arXiv / OpenAlex 論文検索（Tavily / Brave / SearXNG も任意対応）をツール呼び出しで自動実行し、DeepSeek Web モードではネイティブ Web 検索を自動有効化。内蔵専門 Agent に加え、`codex` / `claude` / `gemini` などのローカル CLI や外部 HTTP Agent も安全に連携でき、実行トレースとクリック可能な出典チップを美しく表示します。
1. **推敲インライン Diff & ワンクリック置換**：推敲モードで `Ctrl+Shift+D`（または「对比」）を押すと削除・追加箇所を分かりやすくハイライト。`Ctrl+Enter` で元のエディタへそのまま書き戻し、元のクリップボード内容も自動で復元します。
2. **論文精読 3 点セット**：PDF の不自然な改行・ハイフン分割を自動修復（コード・箇条書き・段落は保護）、レンダリング済み数式のクリックで LaTeX ソースをコピー、API / Web 双方の思考ストリームをリアルタイム表示し回答開始時に自動で折りたたみます。
3. **デスクトップのクジラが入力口に**：画像・スクリーンショット・テキストをクジラへ直接ドラッグ＆ドロップして即解析。クジラをダブルクリックすると、文字選択なしですぐ翻訳・推敲できるクイック入力が開きます。
4. **3 種の専用スキン & 自由なフォント設定**：**海盐肥鱼 Ocean / 晨汐宣纸 Paper / 深海墨夜 Ink** テーマ、システムフォント対応、4 種類のウィンドウ装飾（枠のぞき見 / 透過イラスト / 波模様 / ミニマル）を設定変更と同時に即時反映・自動保存します。

![深海墨夜テーマ](docs/images/v3-ink-night.png)

## 🚀 使い始める

1. [最新リリース](https://github.com/gary1110086/deepseek-dafeiyi-translator/releases/latest)から `DaFeiYi-Windows-x64-v3.1.0.zip` をダウンロードして展開します。
2. **大肥译.exe** を直接ダブルクリックして起動します。**Windows 起動時の自動起動・デスクトップショートカット・スタートメニュー登録**はすべて **設定 → 触发与陪伴** からワンクリックで切り替えられます。
3. **設定 → 接続とモデル**で API キーを入力するか、アプリ内ウィンドウから DeepSeek Web アカウントにログインしてください。

> **動作環境**：Windows 10/11 x64、[.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（Web モードは Edge WebView2 Runtime が必要）。

## 🛠️ ソースからビルド・テスト

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1 -OutputDirectory .\outputs\release-v3.1.0 -Test
```

## 📄 ライセンスと謝辞

コードは [MIT License](LICENSE) で公開しています。第三者ライブラリ・フォント・アニメーション素材のライセンスは [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) および [Assets/Whale/ASSET_LICENSE.md](Assets/Whale/ASSET_LICENSE.md) をご参照ください。デスクトップのクジラは **DeepSeek Harness** の dafeiyu プラグインおよび [dsh-pet](https://github.com/PC2005-cloud/dsh-pet) 素材に着想を得ています。本プロジェクトは非公式の独立開発ツールです。

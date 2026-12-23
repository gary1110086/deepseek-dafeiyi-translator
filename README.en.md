# DaFeiYi · 大肥译 🐟

[Repository layout and build guide](docs/repository-layout.md): feature source lives in `src/DaFeiYi/`, tests in `tests/`, and build/install tools in `scripts/`. Root `build.ps1` and `verify.ps1` remain compatible entry points.

[简体中文](README.md) | **English** | [日本語](README.ja.md)

A floating translation assistant for Windows, with a little whale companion to keep you company while you read papers, look up terms, and understand equations. Select some text and click the small button to translate or explain it, switch to automatic or clipboard translation, or simply let her stay on your desktop.

[**Download for Windows**](https://github.com/gary1110086/dafeiyi/releases/latest) · [**Quick start**](docs/getting-started.en.md) · [**Report an issue**](https://github.com/gary1110086/dafeiyi/issues/new/choose)

**DeepSeek website account / API · One reading popup · Markdown & math · An interactive desktop whale**

Choose Simplified Chinese or English controls in Settings → Reading (restart after saving). Choose Chinese, English or Japanese answers independently.

![DaFeiYi's reading popup and whale companion on an example desktop](docs/images/desktop-companion.png)

## Local quality update (v1.2.2)

- Rejected questions stay editable. Failed requests or topic saves restore the question for editing and retry.
- Opening current materials cancels the previous ordinary translation; late answers cannot replace the material question.
- History retains up to 30 recent whole conversations within a 16 MiB storage budget, removing the oldest entries when needed so restart remains reliable.
- Packages include Chinese, English and Japanese READMEs, offline guides and showcase images. Regular verification now covers reading dialogs, image ingestion and speech UI.

## Get started

v1.2.1 adds drag, paste and multi-file previews: drop PNG/JPEG/BMP files into the popup or material window, or paste a screenshot with Ctrl+V in the question box. **Image + → Image file** also selects up to four files at once. Remove unwanted images in the preview, then **Add images** to add the batch together. Cancel keeps prior materials unchanged. Duplicates are skipped; capacity or save failures keep the complete preview for repair and retry. Ordinary text paste still works normally.

**v1.2.1** supports quick questions about text and images. Ordinary selection follow-ups stay with the selected passage. Click **Add text** to combine selected passages deliberately; use **Image +**, file drops or Ctrl+V for images, then confirm **Add images** in the preview. Screenshot selection supports **Use for question**. Adding does not send content; asking sends the current materials and the latest six completed turns.

Materials use readable labels such as **Text 1** and **Image 1**. Questions and answers enter encrypted history automatically, including follow-ups and a content summary of up to 6000 characters; history does not store original images. **Save as topic** is optional and preserves all original materials and completed turns in encrypted local storage. Its suggested name comes from the first question. Reopen saved topics explicitly; startup defaults to a fresh question. **New question** starts fresh. Changing materials resets the active context's turns while completed history remains available.

Local development build **v1.1.4** adds offline read aloud. Click **Read** in the popup to hear the source, or select part of the answer first to hear that selection. Click again to stop. Right-click for the whole answer, installed Windows voices, and Slow / Normal / Fast speed. Voice and speed are saved automatically. Reading uses local speech synthesis without model calls, text uploads or audio files; answer Markdown, link URLs and equations are omitted. Hiding the popup or starting a new request stops playback.

1. Download **DaFeiYi-Windows-x64-v1.1.2.zip** from the [latest release](https://github.com/gary1110086/dafeiyi/releases/latest) and extract the entire archive. The Source archive is for developers.
2. Run **安装到桌面.cmd** for a desktop shortcut, or **安装并开机启动.cmd** to also start at Windows sign-in. You can also run **轻译.exe** directly.
3. Open **Settings → Connection & models**. Sign in to the website inside the app, check readiness, then return; a Chrome login is independent. Alternatively, enter your own API key.
4. Select a sentence and click Translate / Explain. To try it locally first, open **Settings → Getting started → Try selection demo**. No account or API is needed for the demo.

| Reading style | Mode | When text is sent |
|---|---|---|
| Look up text when needed | Button | After clicking Translate / Explain |
| Read continuously | Automatic | After selecting and pausing |
| Translate copies from PDFs or other apps | Clipboard | After copying new text |
| Keep the whale as company | Companion | No automatic capture or translation |

Click the whale to switch modes; hold and drag to move her. Clipboard mode sends newly copied text. Switch to Button or Companion before copying private material.

Supports Windows 10/11 x64 with .NET Framework 4.8. Website mode also needs the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/), commonly present on recent Windows/Edge installations. No Python, Node.js or Electron installation is required.

## v1.1.2: a smoother first use

- **Getting started** brings the local demo, connection settings, mode selection and troubleshooting together in both interface languages.
- Demo actions return to the current settings window instead of opening another one. Choosing Companion in the demo changes the draft; save to apply it.
- Update discovery uses the fixed GitHub repository ID, so renames do not break release lookup. Download-source, SHA-256 and manifest checks remain in place.
- If an older version cannot check updates after a rename, manually install this version over it once. Login, keys, history, saved terms and custom backgrounds are preserved.

## Meet your desktop companion

She can sit quietly on your desktop, enjoy a head pat, or have a little token snack. Just want some company? Right-click her and choose **仅陪伴 · 关闭划词** (Companion only · Disable selection translation).

![The whale companion idling, enjoying a head pat, and eating tokens](docs/images/pet-interactions.png)

Drag her to the left or right edge of the screen and she will tuck herself away, leaving her head peeking out. Move your mouse closer to bring her back with a continuous animation; move away and she will tuck herself away again.

![Continuous animation of peeking, revealing, and tucking away at the right screen edge](docs/images/edge-peek.gif)

These previews combine this version's character sprites, edge animation logic, and a popup screenshot with a clean example desktop. They contain no personal desktop or account information. Companion interactions run locally, without model requests or API usage.

<details>
<summary>A closer look at the translation popup</summary>

Both website-account and API responses appear in the same floating window, with support for Markdown tables and mathematical notation.

![A DeepSeek website-account response rendered in DaFeiYi's floating window](docs/images/preview.png)

</details>

## New in v1.1.1

- Click anywhere on the whale or right-click to open its menu. All four modes appear at the top; hold and drag to move it.
- Modes, reading tools, history and terms, companion interactions, and display preferences are grouped. The tray follows the same order.
- Selecting a mode resumes recognition so a previous pause does not silently block it. Companion mode still suppresses automatic translation.
- Settings can open the website in Chrome, or the default browser when Chrome is absent. This helper uses a separate session and does not sign the app in.
- **Settings → Updates & about → Check for updates → Save & update** downloads, verifies, replaces program files and restarts. Failed replacements restore old files without clearing user data.

System-browser login needs a callback authorization flow or a browser extension to connect back to the app. Official [DeepSeek Harness](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/credentials/deepseek-account-platform/README.md) uses platform authorization and PKCE callbacks for inference access; it differs from the chat website session and does not imply free website chat. DaFeiYi currently signs its website session in inside the app. Closing that account window keeps the session.

### Keep your local data when updating

Selection history now saves the initial result and subsequent follow-ups. Open a history entry to read the complete conversation and continue asking, including after restarting the app. Entries show their follow-up count and support the initial turn plus six follow-ups. Follow-ups that older builds never saved cannot be recovered.

API settings, website sessions, the last 30 history entries, saved terms and imported backgrounds live in `%LOCALAPPDATA%\LightTranslate`, separate from program files. Updates preserve this directory, shortcuts and startup preferences. Checks contact public GitHub without sending personal settings. Downloads are SHA-256 verified, package files are checked against their manifest, and replaced files are backed up.

For the first upgrade from v1.1.0 or earlier, download and fully extract the new package, then run **安装到桌面.cmd** or **安装并开机启动.cmd** directly over the existing installation. No uninstall is required; keep the user data directory. From v1.1.1 onward, future upgrades can run in Settings. Moving to a different computer is a separate migration: Windows-encrypted API credentials and browser sessions are not guaranteed to work across accounts.

## New in v1.1

- Website composer controls are located by visible inputs and Chinese/English semantics; ordinary translation no longer requires a thinking toggle.
- The sign-in action selects website mode immediately. Sign in inside the app, then click **Done signing in · return**. **Check website** inspects readiness without sending a question.
- Failures keep your source, current crop and follow-up question. Use **Check website / sign in** and **Retry this request**. Unsent website text or attachments are preserved, with no automatic API fallback.
- **Ctrl+Alt+S → Image / formula**: crop, preview, then explain a formula, analyze a chart, or read and translate. Images are understood visually, beyond text OCR. Unclear or cropped information can still cause errors.
- API images use **deepseek-flash** by default. Website images use your account's upload control. Capabilities, limits and charges depend on the service.
- Separate interface and answer languages, a local first-run selection demo, and a latest-release download link in Settings.
- Run the new release's installer to update; user credentials, login, history and saved terms remain in the user profile.

## Features

- Four modes: click to translate, automatic translation, clipboard translation, and companion only. The selection button has its own drag handle.
- DeepSeek website-account and API connections, with quick-response and deep-thinking options.
- Local rendering of Markdown headings, lists, code, tables, and LaTeX equations.
- A draggable, resizable popup that can be pinned. When unpinned, clicking another app dismisses it; closing it while a response is generating cancels the request.
- Follow-up questions about the current passage, the latest 30 completed records, saved terms, personal notes, and preferred translations.
- Two built-in backgrounds, custom backgrounds, and adjustable font size and line spacing.
- Head pats, tail movements, token snacks, dragging, and animated peeking at either screen edge. These interactions do not send model requests.

| Shortcut | Action |
| --- | --- |
| Ctrl + Alt + D | Read the selection; try copying it if direct selection access is unavailable |
| Ctrl + Alt + V | Translate text already copied to the clipboard |
| Ctrl + Alt + S | Text OCR, or crop formulas, charts and images |
| Esc | Dismiss the result |
| Ctrl + E | Switch between compact and expanded views |

Selection detection depends on whether the source app exposes its selected text. If it does not, use copying or screen OCR. OCR output can be edited; equations and text with multiple columns may not be recognized accurately.

## Website troubleshooting

1. Select **Website account** and click **Use website / sign in**. Complete sign-in inside the app; external browser sessions are separate.
2. Complete any verification and click **Done signing in · return**. Settings shows whether the page is ready.
3. Click **Retry this request** in the popup. If a website draft exists, handle it in the account window first.
4. If it still fails, use **Export diagnostics** and include the displayed error. No password, cookies or API key are needed.

## Privacy and connections

**The release contains no developer API key, login session, personal settings, history, saved terms, or custom backgrounds. Everyone uses their own account.**

- Personal data stays locally under `%LOCALAPPDATA%/LightTranslate/`. API keys, history, and saved terms are encrypted using the current Windows user's credentials.
- Successful website sessions are also encrypted for the current Windows user in `website-session.dat`, outside the browser database. Reopening preserves the session; browser database loss can recover it. Signing out or website rejection clears it. Account passwords are not saved, and server-expired sessions still require authentication.
- Website sign-in uses a separate WebView2 profile. The app does not read your account password or export cookies; you complete any verification on the website yourself.
- Text OCR runs locally. Image understanding sends the confirmed crop, never the full screen. Ordinary image follow-ups resend the crop and context; ordinary history saves its label and answer without image bytes. Current question materials stay in memory until explicitly saved as a topic. Questions, answers and a content summary of up to 6000 characters enter encrypted history without image bytes. Saved topics preserve original materials and completed turns separately in Windows-encrypted reading-dialogs.dat. Asking sends the current materials.
- Exported connection diagnostics contain only status and WebView2 version, without accounts, cookies, keys, source text or chats.
- Automatic and clipboard modes send the corresponding text for processing. Choose a mode that fits your workflow; API charges belong to your own account.
- Website-account mode works through a web session and may need updates when the website changes. A failure does not automatically switch to the paid API.

This is an unofficial project with no affiliation with DeepSeek.

## Build and verify

After downloading the source, run the following in its directory:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The build uses the .NET Framework C# compiler (`csc`) provided by Windows. Dependencies, fonts, sprite sheets, and licenses are included.

Run `verify.ps1` for local verification. These checks use a local mock service and do not need a real API key. Tests briefly create windows and move the mouse.

Real image connection tests are explicit: `--vision-connect-test <output-directory> web|api`. They send a synthetic shape image; the API test has a small usage charge and is excluded from regular verification.

The real website-account test must be invoked explicitly with `--web-connect-test <output-directory>`. It sends short test questions through your own website account and is not run automatically by the regular verification script.
Reading dialog UI checks use `--reading-dialog-test <output-directory>` with isolated data and mock services. The explicit `--reading-live-check <output-directory>` sends two generated shapes through the current website account. Exit the existing app first; it does not read personal screenshots or saved reading materials.

## License

The code is licensed under [MIT](LICENSE). Third-party animations, fonts, and DLLs retain their own licenses; see the [third-party notices](THIRD_PARTY_NOTICES.md). Built-in backgrounds are shared with this release and do not thereby become covered by the code's MIT license. Character and trademark rights remain with their respective owners.

## Animation credits and acknowledgments

DaFeiYi's desktop whale animations were inspired by **DeepSeek Harness's dafeiyu desktop-pet plugin** and use the [dsh-pet](https://github.com/PC2005-cloud/dsh-pet) animation assets adopted by that plugin. We adapted them for desktop companionship, translation status feedback, head pats and token snacks, and peeking at either screen edge.

Thank you to the original project authors and asset creators for bringing this lovely whale to more people's reading and learning. The assets retain their original copyrights and licenses; see the [visual asset notice](Assets/Whale/ASSET_LICENSE.md). This is an independently developed, unofficial tool with no official affiliation or partnership with DeepSeek, DeepSeek Harness, or the related original projects.

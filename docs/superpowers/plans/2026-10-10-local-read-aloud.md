# Local Read Aloud Implementation Plan

> **For agentic workers:** Use superpowers:subagent-driven-development. Preserve the existing uncommitted login fixes. The user already selected the local speech design; execute within that scope.

**Goal:** Add deliberate offline reading of source, answer and selected answer text, with stop, voice and speed controls, then install the verified build.

**Architecture:** A lazy speech reader controls an injectable engine with playback generations; the Windows implementation wraps System.Speech. A partial PopupView implements the compact controls and lifecycle hooks. Preferences use the existing Settings copy/save/load flow.

**Tech Stack:** C# 5, .NET Framework 4.8, WPF, System.Speech from the Windows Framework GAC, current build/self-test and isolated UI test helpers.

## Chunk 1: Backend

Files: new `SpeechPlayback.cs`, `SpeechChecks.cs`; modify `build.ps1`, `Tests.cs` only for reference and registration.

- [x] Add compilable contract/stubs and tests that fail because speech behavior is absent. Build with `./build.ps1 -Test -OutputDirectory ./outputs/read-aloud-engine`; record failing checks.
- [x] Implement `SpeechVoice` (Name, Language), `ISpeechEngine` (Voices, Completed(id,errorCode), Speak(id,text,voice,rate), Stop, Dispose) and lazy `SpeechReader(factory,dispatch)`.
- [x] Reader exposes Changed, IsSpeaking, ErrorCode, Voices, `Read(text,markdown,voice,rate)`, Stop, Dispose. Empty voice means automatic selection. Generation guards stale completion/cancellation. Clamp rate to -5..5.
- [x] Implement pure text preparation for answer Markdown and language selection (Chinese/English), with safe generic error codes and no audio/text logging.
- [x] Wrap installed enabled Windows voices, Prompt identities, cancellation, default audio device and optional internal memory-stream output for silent tests.
- [x] Verify replacement/stop/disposal, missing voices, HTML/SSML-looking text handled as plain text, text cleanup and actual synthesized nonempty PCM WAV. Keep hardware speaker output out of automatic checks.

## Chunk 2: UI and preferences

Files: new `SpeechPopup.cs`, `SpeechUiTests.cs`; modify `Views.cs`, `Core.cs`, `App.cs`, `ProductLanguage.cs` minimally.

- [x] First add reflection-based failing UI/preference tests; expose a `--speech-ui-test <folder>` dispatch with isolated settings/profile and fake audio backend.
- [x] Make PopupView partial. Add InitializeSpeech(resultTools), content/request stop hooks, hidden/closed disposal, and `DisposeSpeech()` called by AppController.Dispose. Configure speech through SetAppearance.
- [x] Add compact labeled button and context menu. UI choice of source/answer/selection must be verified; busy answers and image-only source cannot be read accidentally. Explicit selected answer text takes priority for default action.
- [x] Persist Settings.SpeechVoice (empty automatic) and Settings.SpeechRate (0 default, range -5..5), and fire SpeechPreferencesChanged to save through controller. Preserve other fields on settings reload.
- [x] Preserve current speech preferences when an already-open SettingsView saves an unchanged opening snapshot, mirroring the existing font/spacing merge. Add a regression for that stale-dialog sequence.
- [x] Update English mappings; normalize error messages without exposing exception internals; render failures near speech control without replacing translation connection state.
- [x] Test no autoplay, menu contents, current-generation UI state, hiding/content replacement/new requests stopping, English labels, preference roundtrip, and controller disposal.

## Chunk 3: Delivery

- [x] Review implementation for spec compliance and then code quality; resolve findings with fresh checks.
- [x] Run self-test, speech UI test, memory WAV synthesis, existing reading UI test and relevant login persistence regression. Confirm zero failures.
- [x] Update bilingual README and short usage guide; bump 1.1.4 version metadata consistently.
- [x] Build a clean package containing only allowed program assets and SHA-256 manifest. Update installed program using the already fixed update script; preserve settings and encrypted login vault.
- [x] Verify installer reports updated, installed EXE hash matches build, startup receipt is 1.1.4 and real website remains signed in. Confirm desktop/startup links point at installed executable.
- [x] Report speech access and concise concrete session example, without claiming real reboot or physical speaker playback was observed unless tested.

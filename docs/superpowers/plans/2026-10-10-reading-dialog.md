# Reading Dialog Implementation Plan

> **For agentic workers:** REQUIRED: Use superpowers:subagent-driven-development. Preserve all existing login and speech changes; the user approved this design. Do not commit unrelated dirty files.

**Goal:** Install a named, persistent reading dialog where deliberately added text and images jointly support questions.

**Architecture:** ReadingDialog.cs owns bounded sessions, stable materials, immutable request snapshots and transactional encrypted storage. ReadingTransport.cs serializes snapshots for API/website, with batch website attachments. ReadingPopup.cs and ReadingController.cs connect explicit UI actions, lifecycle and streaming generation guards using existing WPF patterns.

**Tech Stack:** C# 5, .NET Framework 4.8, WPF, existing SSE/WebView2, CurrentUser DPAPI.

## Chunk 1: Model and storage

Files: ReadingDialog.cs, ReadingDialogChecks.cs; Tests.cs registration. Contract: ReadingMaterial(Id,Text,Image), ReadingTurn(Question,Answer), ReadingSession(Id,Title,Materials,Turns,NextMaterialId), ReadingSnapshot(Title,Materials,Turns), ReadingStore(path=null) with Sessions, Active, Activate(id), Create(title), Rename(title), AddText(text), AddImage(image), Remove(materialId), Clear(), Complete(question,answer), Snapshot(). Expose constants and versions, use copies to prevent accidental mutation. Null path means isolated in-memory store; DefaultPath separate reading-dialogs.dat.

Methods AddText/AddImage return ReadingMaterial; duplicate returns existing copy without mutation. Create/Activate return ReadingSession. ReadingStore.Version is incremented only on committed state changes. DTO properties/public fields must remain serializable under JavaScriptSerializer; snapshots contain cloned materials/turns and SessionId/Version for controller guards. Complete rejects questions over 6000/answers over 16000. Keep next M ID on Clear. Serializer/file bounds and import pixel limits follow amended spec.

- [x] Add contract/stubs and behavioral tests; record RED with build.ps1 -Test into outputs/reading-dialog-model.
- [x] Implement stable IDs, strict bounds, deduplication, material changes clearing completed turns, bounded completion history, snapshots with cloned image bytes.
- [x] Save all session mutations transactionally with atomic DPAPI CurrentUser encryption; reject corrupt/oversized files without overwrite; report safe generic storage errors. Verify independent instance restart, no plaintext, save failure and corruption.
- [x] Run self-test and review spec then quality before dependent work.

## Chunk 2: Transport

Files: ReadingTransport.cs, ReadingTransportChecks.cs; Core.cs temporary Settings.ReadingContext and BuildBody branch; ServiceProfile.cs WebPrompt branch; WebBridgeScript.cs batch attachments; DeepSeekWebView.cs per-request batch cleanup; WebsiteUiTests.cs isolated multi-image fixture. Model contract above.

- [x] Add failing tests for two images and labeled text, preserved history, removed material exclusion and transient settings.
- [x] Generate full API body from immutable snapshot, preserve model/thinking/output settings and all image pixels. Empty image batch remains text-only. Never append reading data to normal history/cache/settings.
- [x] Generate website prompt with stable M IDs, image filename/order map, previous completed question/answers; enforce limits.
- [x] Batch attach images; refuse occupied input and unsupported multi-selection before mutation; wait upload; clean only own batch using generated filenames. Retain legacy single-image semantics.
- [x] Run tests and isolated WebView tests for multi-image receipt, missing multiple capability, private attachments/drafts and cancellation cleanup. Review spec and quality.

## Chunk 3: UI and controller

Files: ReadingPopup.cs, ReadingController.cs, ReadingUiDialogTests.cs; App.cs partial/init/route/add screenshot hook/test CLI/dispose; Views.cs reading strip initialization; OcrOverlay.cs join action; ProductLanguage.cs labels; ImageRequest.cs import helpers if needed.

- [x] First add failing isolated UI tests (--reading-dialog-test folder). No actual sound, model account use, native credential access or real settings writes.
- [x] Add compact reading controls plus material management window with thumbnails, text previews, titles, stable IDs, remove/clear/new/switch. Import file and clipboard images deliberately and add crop from screenshot preview without sending.
- [x] Add current source/image through explicit Join action. Open/restore reading dialog entry in whale menu so a new user can import an image and ask without a previous translation. Ensure source selection itself never changes materials.
- [x] Route follow-up to current reading session when it has materials, snapshot before stream, maintain separate request version and completed history, disable stale commits on cancellation/material changes/switch. No cache of reading answers in normal 30-row translation cache.
- [x] Verify first question, subsequent context, material removal, cancellation/switch, encrypted reopen, errors, controls/no clipping, English labels and existing speech stop lifecycle.
- [x] Review spec then quality; resolve findings with new tests.

## Chunk 4: Delivery

- [x] Update bilingual docs and version metadata to 1.2.0; run fresh self-tests, reading dialog UI, isolated multi-image website, speech UI, old reading UI, login process persistence and updater.
- [x] Build clean package plus SHA256 manifest and archive, excluding all private reading data. Verify every file.
- [x] Restart/install already authorized program; verify installed hash/version, original settings preserved, desktop/startup links and real login saved flag. Explain controls and practical tested limits.

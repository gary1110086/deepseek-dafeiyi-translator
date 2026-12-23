# Image drag, paste and multi-file preview plan

> REQUIRED: Use superpowers:subagent-driven-development for the independently reviewable model task and review the complete UI feature. User approved drag/paste, preview before joining, and multi-file selection. Preserve existing dirty reading/login/speech changes. No public release or broad commit.

**Goal:** Locally install v1.2.1 supporting explicit drag/paste/multi-file image preview, followed by one deliberate atomic join into a reading dialog.

**Architecture:** Existing WPF C#5 and DPAPI ReadingStore. Add a bounded batch operation to ReadingStore; controller owns pending previews; a separate ReadingImagePreviewView displays thumbnails and removal controls. Popup drag events and the follow-up TextBox Paste command only produce preview requests. Existing website/API transport is reused unchanged.

**Decisions:** At most four images per incoming batch. Existing PNG/JPEG/BMP file-size/pixel/output bounds remain. A batch with any invalid file is rejected before a preview opens. Duplicate images do not consume slots; capacity/save failure must leave all prior state unchanged. Confirm targets the session shown when preview opened; switching/creating a session closes the preview, and stale confirmation is rejected. Ordinary text paste still works; clipboard is read only on explicit paste/menu click. Unknown drops never become text or material. Cancelling/removing all preview images changes no material/history and sends no request. Preview windows are related app windows and must not trigger popup dismiss/cancellation. Confirming added materials follows existing reading cancellation/history reset behavior.

## Task 1: Atomic batch store

- [x] Write failing ReadingDialogChecks for AddImages(IEnumerable<ImageRequest>): one commit, stable sequential IDs, duplicates within/current batch, full rollback on invalid/capacity/save failure, cloned input/result bytes and independent encrypted reopen.
- [x] Implement minimal batch mutation with one ValidateMaterials and one Commit; preserve single-image behavior.
- [x] Run RED/GREEN self-test, review model task, resolve findings.

## Task 2: Preview and input integration

- [x] Write failing --image-ingest-test native isolated checks using owned generated image data and fake model service.
- [x] Implement ReadingImagePreviewView + controller prepare/confirm/cancel/cleanup; multi-file picker, image clipboard menu now preview.
- [x] Hook Popup PreviewDragOver/PreviewDrop for image files/bitmap and follow-up Paste command for image bitmap/FileDrop; ordinary Unicode text paste stays standard. Support Ctrl+V and context-menu Paste through WPF command handling. Reading materials manager accepts drops too.
- [x] Verify real routed events/command, preview-before-join, cancel/remove/retry, invalid mixed files, limits/dedup, target-session protection, no model calls, lifecycle and English layout; update existing import UI checks to confirm explicitly.
- [x] Review complete spec/quality and repair findings.

## Task 3: Local delivery

- [x] Version 1.2.1, bilingual docs, fresh self-test + new ingestion UI + existing reading dialog/speech UI and relevant lifecycle/updater tests. No transport change, so no unnecessary live-model calls.
- [x] Build distribution manifest/ZIP excluding private data; verify package and installed files.
- [x] Restart/install already authorized app, verify original settings/reading file hash, shortcuts and safe login saved receipt; report controls/tests.

## Review rulings

- Ruling: Keep an unpinned popup available while an outside left mouse button is held, then dismiss after an outside release. Starting a file drag must not remove its target. Ordinary focus switches and completed outside clicks retain dismissal behavior; holding a text-selection drag may keep the popup visible slightly longer.
- Ruling: Esc cancels only the active image preview and consumes that press through physical key release, preserving the popup and any current model request. A later Esc press retains normal popup dismissal.
- Validation: initial import UI RED 0/13 -> GREEN 13/0; extended paste/remove/save checks GREEN 15/0; production drag/Esc review RED 15/3 -> GREEN 18/0. Native drag uses a separate generated-image WPF source process and production observer/timer, with isolated settings/reading files.

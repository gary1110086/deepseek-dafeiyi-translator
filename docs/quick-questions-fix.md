# Quick questions and optional saved topics

Ordinary selections and follow-ups stay with the selected passage. Saved material libraries are loaded for explicit selection only; they are never activated automatically at startup or attached to a new ordinary question.

The materials window now opens as “这次提问”, with compact text cards, image thumbnails and readable per-type labels. The default title field and automatic “阅读对话 1” creation were removed. Saving a topic is optional, uses the first question as its suggested title, and preserves complete originals and completed turns. Existing encrypted topics keep their data format and can be opened explicitly.

Questions and answers are recorded automatically in encrypted history, including follow-ups. History retains a bounded content summary (up to 6000 characters), not original image bytes. Temporary materials live in memory until a new question, restart or explicit topic save. Deliberate additions can combine multiple selected passages; ordinary translations do not send those accumulated materials. Changing materials resets the active material context's turns, while previously completed history remains available.

Completed material answers display the retained question/answer transcript. Long conversations continue recording in another bounded history entry. Clearing history prevents an existing follow-up from restoring deleted entries. Empty quick inputs cannot fall back to an unrelated old selection.

Validation uses isolated files, generated images and mock services; no real model requests or private materials are used. Reports are in `outputs/quick-questions/`: self-test, reading-dialog, image-ingest, ui, window, reading, speech-ui and update. Installation verification checks every packaged file and confirms that existing settings, history, saved topics and website-session files are unchanged before launch.

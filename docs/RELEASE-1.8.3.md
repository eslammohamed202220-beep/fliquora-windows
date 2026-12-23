# Fliquora 1.8.3 — guided folder setup

The folder editor shows one decision at a time:

1. **Folders:** name the workflow and choose where new files arrive and where results go. New directories are created only after the final save.
2. **Actions:** add one or more saved actions in order, change their steps, or create an action inside setup. The PDF + OCR example is available here. Empty/all-added states explain what to do next.
3. **Review:** check the result and choose automatic processing or a manual batch. Use a manual batch for one PDF/ZIP containing a complete set. More options contains file types, existing files and subfolders.

Back/Next retain your choices. Cancel discards unsaved rule/action edits. Editing an existing saved action also updates other folders that use it, as explained beside the controls. The existing 12-step limit, compatible transitions, separate output folders and original preservation remain in place.

The action picker offers actions that can follow the current result. ZIP ends the sequence; the editor explains how to remove its final step before appending more. **Replace with PDF + OCR** explicitly starts a new action list for this folder and keeps the other saved actions available. Cancelling the folder editor also cancels that replacement.

The actual wheel tutorial and all 1.8.2 workflow/OCR improvements are retained. This update adds no dependency or large asset.

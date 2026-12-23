# Fliquora 1.8.2 — clearer file workflows

Saved actions define **what happens**. You choose files and run the steps from Tools or Run with files. Automatic folders define **when it happens**: incoming files trigger those same steps while Fliquora is running. The manager explains this alongside both pages.

## Photos to a searchable PDF

1. Open Saved actions and choose **Set up PDF + OCR**.
2. Review **Combine into one PDF → Recognize text · Arabic + English**. Change the OCR language if needed, then save.
3. Choose **Run with files…** and select the photos, or run the saved action from Tools.

The result is one searchable PDF, with the images in incoming selection order. Originals are kept. OCR can make mistakes; review recognized text. Combining photos to PDF first is supported, and the OCR step also accepts photos directly. Missing/damaged processing components now produce an explicit repair message rather than an incorrect incompatible-steps message.

## More than one action in a folder

1. Choose Automatic folders → Set up automatic folder.
2. Choose an input folder and a separate results folder.
3. Add saved actions in order. **Edit steps**, **Create a new action…**, and **Use PDF + OCR example** work directly inside setup. Move actions up/down or remove them before saving.
4. For a whole set going into one PDF/ZIP, use **Wait until I click Process waiting files**. Add all pages, then process the waiting set. Automatic mode processes ready arrivals while the app runs and cannot know when your complete set has arrived.

Actions run sequentially, not as independent parallel exports. Each receives the preceding result; only final files are published in one completed output folder. There are at most 12 total steps, and ZIP must be last. Incompatible transitions identify their step and required file type. Existing single-action rules retain their settings. Editing any selected action reconfigures the watcher safely.

## Interface and reliability

- Compact sidebar navigation, outcome-based starter cards, numbered steps and input/result summaries.
- Content-sized buttons and fewer simultaneous folder commands. Processing is disabled when no files are waiting.
- Friendly **Arabic**, **English**, and **Arabic + English** labels; internal recognition codes remain internal.
- A real pinned TrueType PDF font replaces an accidentally downloaded Git symlink filename. OCR checks its font before use; regression coverage inspects the font embedded in a generated PDF.
- Live-wheel practice rejects unrelated file drops, protects file selection, and isolates cleanup between successive demonstrations.
- Detect WPS registrations overriding Microsoft Office COM servers rather than advertising unsupported Microsoft automation. Local Office-independent tools remain available; Microsoft print-layout exports require Microsoft Office registered for automation.
- Existing WPF controls, vector assets and processing engines are reused. No new UI framework, network processing, video asset or large dependency is added.

The layout follows [Microsoft's button guidance](https://learn.microsoft.com/en-us/windows/apps/design/controls/buttons), [contextual command guidance](https://learn.microsoft.com/en-us/windows/apps/design/basics/commanding-basics), and [plain UI writing guidance](https://learn.microsoft.com/en-us/windows/apps/design/style/writing-style). No third-party template or proprietary asset is copied.

This is a beta; broader clean Windows 10/11, Explorer/DPI, signing and exact dependency-redistribution review remain open. Existing Office/media/PDF limitations remain as documented in README.md.

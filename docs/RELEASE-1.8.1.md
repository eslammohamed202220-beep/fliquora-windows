# Fliquora 1.8.1 — clearer actions and real-wheel practice

## Learn with the app itself

The first-run guide now offers Show me on the wheel or Try it myself. It opens the actual application wheel beside a small coach window, creates a local sample PNG, highlights WebP and runs a real PNG-to-WebP conversion. The result can be opened. Manual practice provides a real local file-drop payload; the sample can be dragged onto the wheel, with the configured drag shortcut or an Open wheel fallback. Escape / Finish tour closes training. The automated demonstration animates a pointer inside the application; it does not move the system pointer or prove cross-process Explorer dragging.

Training uses the same real conversion queue/engine in an isolated session. It does not write to a user's custom output folder or ordinary Activity history. Temporary sample files are cleaned when the tour finishes, after any in-flight sample conversion. The wheel returns to its ordinary size and behavior. Reduced-motion settings shorten the pointer animation. Personal files are not used by the demonstration.

## Understand the new tools

- Tools → Saved actions opens a compact, bounded window. Empty lists are replaced by explained goals: Photos ready to share, Searchable document, Video under 20 MB and Build your own.
- Each saved action shows supported inputs, its ordered steps and the finished output. The editor shows numbered steps, editable settings and a result summary before Save action. Existing recipes retain their stored schema and settings.
- Automatic folders explains input → saved action → results. It supports suggested folders created on Save, folder pickers, readable status and direct input/results-folder buttons. Combining ZIP/PDF recipes recommends waiting for an explicit batch; other actions can process arrivals automatically. New-rule extension filters follow the action so video workflows do not silently watch only photos.
- Customize wheel explains visibility/order and previews the first six action names. Size compression starts with an upload-limit example and keeps detailed quality settings optional. Scanning uses readable Arabic/English labels and explains selectable text.

## Update reliability

The 1.8.0 guide reused the preferences-open flag. An otherwise idle application therefore refused the installer's graceful shutdown while its guide was open, and Setup incorrectly suggested that conversions were active.

In 1.8.1, the read-only guide can close during an idle update. Actual preferences, file pickers/editors and pending/running conversions still block the update to protect changes and output files. The installer queries the current user's application over its local named pipe and displays the specific blocker. The query does not open the wheel or enqueue work. Setup never terminates an active application forcibly.

When updating a release older than 1.8.1, close its Welcome to Fliquora guide with Later once; the older running process cannot acquire the new shutdown behavior until it has been replaced. The new installer explains this explicitly if an older guide remains open.

This maintenance update adds no dependencies or large assets. All 1.8 processing features and existing preferences remain available. Existing beta limitations, including signing, clean-machine coverage and redistribution review, remain unchanged.

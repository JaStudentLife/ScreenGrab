# ScreenGrab for Windows

Open `ScreenGrab.exe` to take screenshots or record the screen. The portable ZIP contains the executable and its companion `ScreenGrab.Video.dll`. Extract both into the same folder. In the source workspace, the built app is in `dist`. The app runs on x64 Windows 10 version 2004 or later and Windows 11 with .NET Framework 4.8 and Windows Media Foundation. Windows N editions need the Media Feature Pack for video.

## Install and start with Windows

Run `install.cmd` from the project folder (after `build.cmd`) or from an extracted ZIP. It copies ScreenGrab to `%LOCALAPPDATA%\Programs\ScreenGrab`, adds a Start Menu shortcut, and registers ScreenGrab to start at sign-in. At sign-in it starts with `--background`, which puts it in the notification area without opening the window, and the shortcuts are ready. Turn startup on or off with **Start with Windows** in the tray menu. `uninstall.cmd` removes the app, shortcut, and startup entry and keeps your captures.

## Capture and mark up

Choose **Screenshot**, select **Full screen** or **Selected area**, and press the capture button. Full screen includes all connected displays. For an area, drag across the frozen desktop and release to capture. Press **Esc** to cancel.

The floating thumbnail appears near the bottom-right corner of the display where you finished the capture.

- **Click** the thumbnail to mark up the screenshot. Use the pen, highlighter, arrow, rectangle, ellipse, or text tool. Choose a color and stroke width. **Undo** and **Redo** work until you save.
- **Right-click** the thumbnail for **Copy**, **Copy and Delete**, **Save as**, or **Delete**. Copy places a screenshot on the clipboard as an image and a recording as a file.
- **Drag** the thumbnail into a folder, email draft, or another app that accepts files. An accepted drop removes the original from ScreenGrab. Canceling the drag keeps it.
- In the editor, **Done** saves your markup. **Copy** and **Save as** include the current marks. **Delete** removes the capture and closes the editor.

The newest capture gets the floating preview. Earlier captures stay in **Recent captures** and in `%LOCALAPPDATA%\ScreenGrab\Captures`. **Open folder** takes you there. ScreenGrab deletes its own capture when requested. Copies you exported remain at their destinations.

For file drops and video clipboard copies, ScreenGrab stages a transfer file so the receiving app can finish reading it. It clears day-old transfers at startup and hourly while running, and keeps any file still referenced by the clipboard.

## Record

Choose **Screen recording**, choose a full screen or area, and start. Use the floating **Stop** button, tray menu, or **Ctrl + Shift + 6** to finish. Click the resulting thumbnail to play the MP4, or right-click or drag it like a screenshot.

Recordings contain H.264 video and the mouse pointer. They are silent and target 24 fps. Larger captures scale to fit 1920 × 1080, or 1080 × 1920 in portrait orientation. The selected area remains fully visible. The recording control requests exclusion from Windows screen capture.

## Global shortcuts

| Shortcut | Action |
| --- | --- |
| Ctrl + Shift + 3 | Capture the full desktop |
| Ctrl + Shift + 4 | Select a screenshot area |
| Ctrl + Shift + 5 | Open ScreenGrab or show the active recording control |
| Ctrl + Shift + 6 | Start a full-desktop recording or stop the active recording |

Closing the main window leaves ScreenGrab available in the notification area. Click its icon to reopen it or choose **Quit ScreenGrab** from the tray menu to exit. If another app owns a shortcut, ScreenGrab reports the conflict and the tray actions remain available.

## Build and verify

The source uses WPF, WinForms, GDI, and the Windows Media Foundation H.264 sink writer. Building requires Visual Studio C++ x64 build tools, a Windows SDK, and the .NET Framework compiler included with Windows. From the project directory, run `build.cmd` or `build.cmd test`.

The test build runs editor, clipboard, file-transfer, and MP4 encode/decode checks on an isolated window station. Two additional interactive checks are available after this build. `build\Checks.exe --capture-ui` briefly captures the desktop and a selected region, records both, and removes the test files. `build\Checks.exe --preview-ui` moves the pointer between test windows to exercise click, right-click, and Windows file drag-and-drop, then restores its position.

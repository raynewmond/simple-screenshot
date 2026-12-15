RectSnip - rectangular region screenshot tool
======================================================================

What it does
----------------------------------------------------------------------
Drag a rectangle on screen. The area inside the rectangle is captured,
shown in a preview window at its original resolution (no scaling, no
recompression), and placed on the Windows clipboard, so you can paste
it with Ctrl+V into any program that accepts images.


Features
----------------------------------------------------------------------
1. Drag to select: only the rectangle you draw is captured.
2. The preview window shows the image 1:1 at its true pixel size and
   never shrinks it. If the image is larger than the window,
   scrollbars appear; the image is still not scaled.
3. The capture is copied to the clipboard in three formats at once:
     - Bitmap                             works with most programs
     - DIB (device-independent bitmap)    Word, Excel, Paint
     - PNG                                browsers, WeChat, most
                                          screenshot and chat tools
4. Lossless end to end: the pixels are copied, never resampled.
   32-bit color, alpha forced to fully opaque, so the image does not
   come out washed out or with semi-transparent edges when pasted
   somewhere else.
5. Multi-monitor aware: it captures the whole virtual desktop, so a
   selection may span several monitors.
6. High-DPI aware: uses Per-Monitor DPI Aware V2, so the coordinates
   stay correct at 125% / 150% / 200% display scaling.
7. Single instance: launching the exe again does not start a second
   background program, it tells the running one to start a capture.


Requirements
----------------------------------------------------------------------
- Windows 10, 64-bit. (Windows 11 works as well.)
- .NET Framework 4.8 or newer.
  It ships with Windows 10 version 1903 and later, so normally there
  is nothing to install. (Windows 7 / 8.1 would need .NET Framework
  4.8 installed separately, and are untested.)
- No installation, no administrator rights, no registry writes, no
  network access.
- The program writes no log or temporary files during normal use
  (unless you turn on debugging, see the end of this file).


Files
----------------------------------------------------------------------
RectSnip.exe    the program, double-click to run (single file, ~26 KB)
RectSnip.cs     the complete C# source, one file, edit and rebuild
readme.txt      this file


Getting started
----------------------------------------------------------------------
1. Double-click RectSnip.exe.
   No main window appears. A small icon shows up in the notification
   area (system tray) near the clock.
2. Press the hotkey to start a capture. The default is Ctrl+Alt+A, but
   the combination actually in effect is shown in the tray menu; see
   "The hotkey" below.
   The screen dims and a hint appears in the middle:
   "拖曳鼠标框选截图区域 · Esc 取消"
   (Drag the mouse to select the capture area - Esc to cancel)
3. Hold the left mouse button down and drag out a rectangle.
   Inside the rectangle you see the real screen, undimmed, and the
   current size is shown next to it, for example 320 x 210.
4. Release the left mouse button.
   - the image is already on the clipboard;
   - a preview window opens, showing the pixel size in its title bar.
5. Paste with Ctrl+V wherever you need it.

To cancel a capture: press Esc, or click the right mouse button.


The hotkey
----------------------------------------------------------------------
The default is Ctrl+Alt+A.

That combination is often already taken by programs that run all the
time, such as QQ, WeChat or DingTalk. On startup RectSnip tries the
combinations below in order and keeps the first one it can register:

    Ctrl+Alt+A
    Ctrl+Shift+A
    Ctrl+Alt+S
    Ctrl+Shift+S

The combination actually in effect is shown in the tray icon tooltip
and in the tray menu; the menu entry reads for example
"截图 (Ctrl+Shift+A)". Trust the menu, not this file.

If all four are taken, a balloon tip reports it. You can still start a
capture by:
    - double-clicking the tray icon;
    - right-clicking the tray icon and choosing the capture entry;
    - or double-clicking RectSnip.exe again.


Interface language
----------------------------------------------------------------------
The user interface is in Chinese. Here are the strings you will see,
with their meaning, so the rest of this file makes sense:

  Tray tooltip     RectSnip · 按 Ctrl+Alt+A 截图
                   (RectSnip - press Ctrl+Alt+A to capture)
  Tray menu        截图 (Ctrl+Alt+A)      Capture
                   退出                  Exit
  Overlay hint     拖曳鼠标框选截图区域 · Esc 取消
                   (Drag the mouse to select the area - Esc cancels)
  Preview title    截图预览 · 320 × 210 像素 · 原始尺寸
                   (Capture preview - 320 x 210 pixels - original
                    size)
  Status bar       已复制到系统剪贴板 · 100% 像素显示，大图可滚动查看
                   · Esc 关闭
                   (Copied to the clipboard - shown at 100% - large
                    images can be scrolled - Esc closes)
  Preview menu     复制图片到剪贴板 (Ctrl+C)
                   (Copy image to clipboard)
                   另存为 PNG...
                   (Save as PNG...)


Tray icon
----------------------------------------------------------------------
Double-click                 start a capture
Right-click, "截图"          start a capture
Right-click, "退出"          quit the program

Windows 10 hides less-used tray icons by default. Click the ^ arrow on
the taskbar to find it, or drag the icon onto the always-visible part.


Preview window
----------------------------------------------------------------------
Title bar: "截图预览 · width × height 像素 · 原始尺寸"
Bottom status bar: says the image is on the clipboard and that it is
being shown at 100% of its pixel size.

Right-click menu:

    "复制图片到剪贴板 (Ctrl+C)"
        Copy image to clipboard. Use it to copy again, for example
        when another program has cleared the clipboard meanwhile.
    "另存为 PNG..."
        Save as PNG. Writes this image to a PNG file of your choice.

Keyboard:
    Ctrl+C    copy to the clipboard again
    Esc       close the preview window (the clipboard is not affected)

Closing the preview window does not remove the image from the
clipboard; you can keep pasting it.


Why a hotkey instead of "drag anywhere to capture"
----------------------------------------------------------------------
If the program listened for every left-button drag in the system, it
would swallow all of them: dragging files, selecting text, moving
windows, dragging scrollbars. The machine would become unusable.

So instead the program is put into capture mode on demand, and only
the rectangle you drag in that mode belongs to the screenshot. Normal
mouse use is completely unaffected and behaves predictably.


FAQ
----------------------------------------------------------------------
Q: I press the hotkey and nothing happens.
A: First look at the tray menu: the combination in brackets may no
   longer be Ctrl+Alt+A. Another program may also have grabbed it, or
   the input method may be in a full-screen state. Double-clicking the
   tray icon always works.

Q: I cannot find the tray icon.
A: Windows 10 hides infrequently used tray icons by default. Click the
   ^ arrow on the taskbar to expand them, or drag the icon onto the
   always-visible area.

Q: Pasting gives a blank image, or the image is incomplete.
A: Most likely the target program only accepts one particular
   clipboard format. Right-click in the preview window and use
   "Save as PNG", then import the file with an Insert Image command.
   The DIB format already covers Word, Excel and Paint.

Q: The capture seems to be one pixel off.
A: The selection follows the usual "left and top inclusive, right and
   bottom exclusive" convention. Dragging from x=100 to x=200 captures
   columns 100 through 199, that is 100 columns, not 101. So the
   captured width always equals the width you dragged.
   The border line you see while dragging is drawn just outside the
   selection so that it stays visible; what is actually captured is
   the area inside the line.

Q: It says "剪贴板复制失败" (clipboard copy failed).
A: The clipboard is temporarily owned by another program, typically an
   input method or a clipboard manager. The image is still in the
   preview window; wait a moment and press Ctrl+C there to retry.

Q: Does it record my screen in the background?
A: No. Only at the moment you press the hotkey (or double-click the
   tray icon, or run the exe again) does it take one snapshot of the
   screen to draw the selection over. When you release the mouse, only
   the selected rectangle is kept; the rest is discarded together with
   the overlay.


Rebuilding from source
----------------------------------------------------------------------
You do not need Visual Studio or any NuGet package. The C# compiler
that ships with Windows is enough:

1. Press Win+R, type cmd, press Enter.
2. Run the following, adjusting the folder to where the source is:

     cd /d "folder containing RectSnip.cs"
     C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
       /nologo /target:winexe /platform:x64 /optimize+
       /out:RectSnip.exe
       /r:System.dll /r:System.Windows.Forms.dll
       /r:System.Drawing.dll RectSnip.cs

   Type it as a single line; the line breaks above are only for
   readability.

3. A successful build produces RectSnip.exe. It prints nothing when it
   succeeds.

The source is about 1100 lines in a single file, with no third-party
dependencies.


Debug log (optional)
----------------------------------------------------------------------
Normal use writes no files at all. If something goes wrong and you
want to see what happened, turn the log on temporarily:

    set RECTSNIP_DEBUG=1
    set RECTSNIP_LOG=D:\RectSnip.log
    RectSnip.exe

If RECTSNIP_LOG is not set, the log goes to %TEMP%\RectSnip.log. It
records the hotkey registration result, the snapshot size, the
selection coordinates and the result of writing each of the three
clipboard formats. Close the console window when you are done; the
program itself is unaffected.


Technical notes
----------------------------------------------------------------------
- Language / UI: C# with WinForms, built as a native 64-bit exe.
- Screen capture: Graphics.CopyFromScreen with
  CopyPixelOperation.SourceCopy, over SystemInformation.VirtualScreen
  so that all monitors are covered.
- Cropping: Bitmap.Clone(rect, PixelFormat), which copies the pixel
  block directly and is therefore lossless by construction.
- Hotkey: RegisterHotKey, on a message-only window (HWND_MESSAGE), so
  no visible window is needed.
- Single instance: a named Mutex; a second launch notifies the
  existing instance through a named EventWaitHandle.
- Clipboard: one DataObject carrying Bitmap, DIB and PNG. If the
  clipboard is busy, the write is retried several times so the copy
  still succeeds.

Only user32.dll and shcore.dll are called directly, for the hotkey and
for DPI awareness.


Version 1.0
----------------------------------------------------------------------
RectSnip, single-file implementation.
One feature only: select a region, preview it at original size, put it
on the clipboard.
The exe carries no version resource; this file describes the
RectSnip.exe and RectSnip.cs listed under "Files" above.
======================================================================

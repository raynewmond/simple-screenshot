// RectSnip - 拖曳矩形框选屏幕区域 -> 原尺寸预览窗口 + 复制到系统剪贴板
// 编译: C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /platform:x64 /optimize+ /out:RectSnip.exe /r:System.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll RectSnip.cs

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    internal const string InstanceMutexName = "RectSnip.Instance.{6E1F3A8B-2C4D-4B9E-9A61-9C0D5E7F2B14}";
    internal const string ActivationEventName = "RectSnip.Activate.{6E1F3A8B-2C4D-4B9E-9A61-9C0D5E7F2B14}";

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [DllImport("shcore.dll")]
    private static extern int SetProcessDpiAwareness(int value);

    [STAThread]
    internal static void Main()
    {
        Trace.Log("Main enter");
        AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
        {
            Trace.Log("UNHANDLED: " + e.ExceptionObject);
        };

        bool createdNew;
        using (Mutex mutex = new Mutex(true, InstanceMutexName, out createdNew))
        {
            if (!createdNew)
            {
                // 已有实例在运行：通知它开始截图，然后退出。
                Trace.Log("signal existing instance; exit");
                SignalExistingInstance();
                return;
            }

            // 尽早创建激活事件，避免第二实例提前启动时信号丢失。
            bool eventCreated;
            using (EventWaitHandle activation = new EventWaitHandle(false, EventResetMode.AutoReset,
                ActivationEventName, out eventCreated))
            {
                Trace.Log("activation event ready created=" + eventCreated);

                EnablePerMonitorDpiAwareness();
                Trace.Log("dpi-aware");
                Application.EnableVisualStyles();
                Trace.Log("visual styles enabled");
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += OnUiThreadException;

                using (TrayContext context = new TrayContext(activation))
                {
                    Trace.Log("context ready; run loop");
                    Application.Run(context);
                    Trace.Log("run loop exited");
                }
            }
        }
    }

    private static void SignalExistingInstance()
    {
        try
        {
            EventWaitHandle handle;
            if (EventWaitHandle.TryOpenExisting(ActivationEventName, out handle))
            {
                using (handle)
                {
                    handle.Set();
                }
            }
            else
            {
                Trace.Log("activation event not found");
            }
        }
        catch (Exception ex)
        {
            Trace.Log("signal failed: " + ex.Message);
        }
    }

    private static void EnablePerMonitorDpiAwareness()
    {
        try
        {
            // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4 (Windows 10 1703+)
            if (SetProcessDpiAwarenessContext(new IntPtr(-4)))
            {
                return;
            }
        }
        catch (Exception)
        {
        }

        try
        {
            // PROCESS_PER_MONITOR_DPI_AWARE = 2 (Windows 8.1+)
            SetProcessDpiAwareness(2);
        }
        catch (Exception)
        {
        }
    }

    private static void OnUiThreadException(object sender, ThreadExceptionEventArgs e)
    {
        Trace.Log("UI EXCEPTION: " + e.Exception);
        MessageBox.Show("RectSnip 发生错误：\r\n" + e.Exception.Message, "RectSnip",
            MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}

/// <summary>仅在设置环境变量 RECTSNIP_DEBUG=1 时写日志，便于排查；正常使用不产生任何文件。</summary>
internal static class Trace
{
    private static readonly object Gate = new object();
    private static readonly bool Enabled =
        string.Equals(Environment.GetEnvironmentVariable("RECTSNIP_DEBUG"), "1", StringComparison.Ordinal);

    internal static string FilePath
    {
        get
        {
            string path = Environment.GetEnvironmentVariable("RECTSNIP_LOG");
            if (string.IsNullOrEmpty(path))
            {
                path = Path.Combine(Path.GetTempPath(), "RectSnip.log");
            }

            return path;
        }
    }

    internal static void Log(string message)
    {
        if (!Enabled)
        {
            return;
        }

        try
        {
            lock (Gate)
            {
                File.AppendAllText(FilePath,
                    string.Format("{0:HH:mm:ss.fff} [{1}] {2}\r\n", DateTime.Now,
                        Thread.CurrentThread.ManagedThreadId, message));
            }
        }
        catch (Exception)
        {
        }
    }
}

internal sealed class CapturedEventArgs : EventArgs
{
    private readonly Bitmap _image;

    internal CapturedEventArgs(Bitmap image)
    {
        _image = image;
    }

    internal Bitmap Image
    {
        get { return _image; }
    }
}

internal sealed class TrayContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly HotkeySink _hotkey;
    private readonly System.Windows.Forms.Timer _delay;
    private readonly ContextMenuStrip _menu;
    private readonly Control _dispatcher;
    private readonly Thread _activationThread;
    private readonly EventWaitHandle _activationEvent;
    private bool _capturing;
    private volatile bool _disposed;

    internal TrayContext(EventWaitHandle activationEvent)
    {
        // 先注册热键，菜单与提示文本才能显示真正生效的组合键。
        _hotkey = new HotkeySink();
        _hotkey.HotkeyPressed += delegate { BeginCapture(); };
        bool hotkeyOk = _hotkey.TryRegister();
        string hotkeyText = hotkeyOk ? _hotkey.RegisteredText : null;

        _menu = new ContextMenuStrip();
        ToolStripMenuItem captureItem = new ToolStripMenuItem(
            hotkeyText == null ? "截图" : "截图 (" + hotkeyText + ")");
        captureItem.Click += delegate { BeginCapture(); };
        ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += delegate { Shutdown(); };
        _menu.Items.Add(captureItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(exitItem);

        _trayIcon = new NotifyIcon();
        _trayIcon.Icon = TrayIcon.Shared;
        _trayIcon.Text = hotkeyText == null
            ? "RectSnip · 双击截图"
            : "RectSnip · 按 " + hotkeyText + " 截图";
        _trayIcon.ContextMenuStrip = _menu;
        _trayIcon.DoubleClick += delegate { BeginCapture(); };
        _trayIcon.Visible = true;

        _delay = new System.Windows.Forms.Timer();
        _delay.Interval = 150;
        _delay.Tick += delegate
        {
            _delay.Stop();
            CaptureNow();
        };

        if (!hotkeyOk)
        {
            _trayIcon.ShowBalloonTip(5000, "全局热键不可用",
                "候选热键都被其他程序占用（常见于 QQ / 微信）。双击托盘图标即可截图，或再次运行本程序唤起截图。",
                ToolTipIcon.Warning);
        }

        // 第二种唤起方式：再次运行 exe 时通过命名事件通知本实例开始截图。
        _dispatcher = new Control();
        _dispatcher.CreateControl();
        IntPtr dispatcherHandle = _dispatcher.Handle; // 强制创建句柄，供 BeginInvoke 使用
        Trace.Log("dispatcher hwnd=0x" + dispatcherHandle.ToInt64().ToString("X"));
        _activationEvent = activationEvent;
        _activationThread = new Thread(WatchActivation);
        _activationThread.IsBackground = true;
        _activationThread.Name = "RectSnip.Activation";
        _activationThread.Start();
    }

    private void WatchActivation()
    {
        while (!_disposed)
        {
            try
            {
                if (!_activationEvent.WaitOne(500))
                {
                    continue;
                }
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (Exception ex)
            {
                Trace.Log("activation wait failed: " + ex.Message);
                return;
            }

            if (_disposed)
            {
                return;
            }

            Trace.Log("activation signal received");
            try
            {
                _dispatcher.BeginInvoke((MethodInvoker)delegate { BeginCapture(); });
            }
            catch (Exception ex)
            {
                Trace.Log("activation dispatch failed: " + ex.Message);
                return;
            }
        }
    }

    private void BeginCapture()
    {
        if (_capturing || _disposed)
        {
            Trace.Log("BeginCapture skipped capturing=" + _capturing + " disposed=" + _disposed);
            return;
        }

        Trace.Log("BeginCapture");
        _capturing = true;
        _delay.Start();
    }

    private void CaptureNow()
    {
        if (_disposed)
        {
            return;
        }

        Trace.Log("CaptureNow enter");
        Bitmap snapshot = null;
        try
        {
            Rectangle bounds = SystemInformation.VirtualScreen;
            Trace.Log("virtual screen = " + bounds);
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                throw new InvalidOperationException("无法获取屏幕尺寸。");
            }

            snapshot = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(snapshot))
            {
                g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
            }

            Trace.Log("screenshot taken");
            Pixels.MakeOpaque(snapshot);
            Trace.Log("opaque applied");

            CaptureOverlay overlay = new CaptureOverlay(snapshot, bounds);
            snapshot = null;
            overlay.Captured += OnCaptured;
            overlay.FormClosed += delegate { _capturing = false; };
            overlay.Show();
            overlay.Activate();
            Trace.Log("overlay shown");
        }
        catch (Exception ex)
        {
            _capturing = false;
            Trace.Log("CaptureNow FAILED: " + ex);
            if (snapshot != null)
            {
                snapshot.Dispose();
            }

            MessageBox.Show("截图失败：" + ex.Message, "RectSnip",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnCaptured(object sender, CapturedEventArgs e)
    {
        Trace.Log("OnCaptured enter");
        Bitmap image = e.Image;
        if (image == null)
        {
            return;
        }

        string error;
        bool copied = ClipboardWriter.TryPutImage(image, out error);
        Trace.Log("clipboard copied=" + copied + " error=" + (error ?? "<none>"));

        if (!copied)
        {
            _trayIcon.ShowBalloonTip(4000, "剪贴板复制失败",
                "预览窗口仍可查看图片，可右键重新复制。" + (string.IsNullOrEmpty(error) ? "" : "\r\n" + error),
                ToolTipIcon.Warning);
        }

        try
        {
            PreviewForm preview = new PreviewForm(image, copied);
            preview.Show();
            preview.Activate();
            Trace.Log("preview shown");
        }
        catch (Exception ex)
        {
            Trace.Log("preview FAILED: " + ex);
            image.Dispose();
        }
    }

    private void Shutdown()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _delay.Stop();
        _trayIcon.Visible = false;
        _hotkey.DisposeSink();
        try
        {
            _activationEvent.Set(); // 唤醒监听线程，使其尽快退出
        }
        catch (Exception)
        {
        }

        _dispatcher.Dispose();
        _trayIcon.Dispose();
        _menu.Dispose();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _delay.Dispose();
            _hotkey.DisposeSink();
            try
            {
                _activationEvent.Set();
            }
            catch (Exception)
            {
            }

            _dispatcher.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _menu.Dispose();
        }

        base.Dispose(disposing);
    }
}

internal sealed class HotkeySink : NativeWindow
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyId = 0x5A1;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;

    private bool _registered;

    internal event EventHandler HotkeyPressed;

    /// <summary>实际生效的热键描述（按候选顺序取第一个注册成功的）。</summary>
    internal string RegisteredText { get; private set; }

    internal HotkeySink()
    {
        CreateParams cp = new CreateParams();
        cp.Caption = "RectSnip.HotkeySink";
        cp.Parent = new IntPtr(-3); // HWND_MESSAGE: 仅接收消息的窗口
        CreateHandle(cp);
        RegisteredText = null;
    }

    /// <summary>按优先级尝试多个候选热键，避免与 QQ / 微信等常驻程序冲突。</summary>
    internal bool TryRegister()
    {
        if (_registered)
        {
            return true;
        }

        // Ctrl+Alt+A 最常见，但也最容易被抢占，因此准备退路。
        string[] texts = { "Ctrl+Alt+A", "Ctrl+Shift+A", "Ctrl+Alt+S", "Ctrl+Shift+S" };
        uint[][] combos =
        {
            new[] { ModControl | ModAlt | ModNoRepeat, (uint)Keys.A },
            new[] { ModControl | ModShift | ModNoRepeat, (uint)Keys.A },
            new[] { ModControl | ModAlt | ModNoRepeat, (uint)Keys.S },
            new[] { ModControl | ModShift | ModNoRepeat, (uint)Keys.S }
        };

        for (int i = 0; i < combos.Length; i++)
        {
            if (RegisterHotKey(Handle, HotkeyId, combos[i][0], combos[i][1]))
            {
                _registered = true;
                RegisteredText = texts[i];
                Trace.Log("RegisterHotKey hwnd=0x" + Handle.ToInt64().ToString("X") +
                          " ok=True combo=" + RegisteredText);
                return true;
            }

            Trace.Log("RegisterHotKey failed combo=" + texts[i] + " err=" + Marshal.GetLastWin32Error());
        }

        RegisteredText = null;
        return false;
    }

    internal void DisposeSink()
    {
        if (_registered)
        {
            UnregisterHotKey(Handle, HotkeyId);
            _registered = false;
        }

        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
        {
            Trace.Log("WM_HOTKEY received");
            EventHandler handler = HotkeyPressed;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        base.WndProc(ref m);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}

internal sealed class CaptureOverlay : Form
{
    private readonly Bitmap _snapshot;
    private readonly Bitmap _dimmed;
    private readonly Font _hintFont;
    private readonly Brush _dimBrush;
    private readonly Pen _borderPen;
    private readonly Pen _borderShadow;
    private readonly Brush _labelBackBrush;

    private Point _start;
    private Point _current;
    private bool _dragging;
    private bool _done;

    internal event EventHandler<CapturedEventArgs> Captured;

    internal CaptureOverlay(Bitmap snapshot, Rectangle bounds)
    {
        _snapshot = snapshot;
        _dimmed = BuildDimmed(snapshot);
        _hintFont = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular, GraphicsUnit.Point);
        _dimBrush = new SolidBrush(Color.FromArgb(200, 0, 0, 0));
        _labelBackBrush = new SolidBrush(Color.FromArgb(205, 0, 0, 0));
        _borderShadow = new Pen(Color.FromArgb(150, 0, 0, 0), 3F);
        _borderPen = new Pen(Color.FromArgb(255, 60, 170, 255), 1F);

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        ShowInTaskbar = false;
        TopMost = true;
        Cursor = Cursors.Cross;
        KeyPreview = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    private static Bitmap BuildDimmed(Bitmap snapshot)
    {
        Bitmap dimmed = new Bitmap(snapshot.Width, snapshot.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(dimmed))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(snapshot, new Rectangle(0, 0, snapshot.Width, snapshot.Height),
                0, 0, snapshot.Width, snapshot.Height, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            using (Brush shade = new SolidBrush(Color.FromArgb(112, 0, 0, 0)))
            {
                g.FillRectangle(shade, 0, 0, dimmed.Width, dimmed.Height);
            }
        }

        return dimmed;
    }

    private Rectangle SelectionRect()
    {
        int x = Math.Min(_start.X, _current.X);
        int y = Math.Min(_start.Y, _current.Y);
        int w = Math.Abs(_current.X - _start.X);
        int h = Math.Abs(_current.Y - _start.Y);
        return new Rectangle(x, y, w, h);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.DrawImageUnscaled(_dimmed, 0, 0);

        Rectangle sel = SelectionRect();
        sel.Intersect(new Rectangle(Point.Empty, _snapshot.Size));
        if (sel.Width > 0 && sel.Height > 0)
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(_snapshot, sel, sel, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;

            g.DrawRectangle(_borderShadow, sel.X - 1, sel.Y - 1, sel.Width + 1, sel.Height + 1);
            g.DrawRectangle(_borderPen, sel);

            string sizeText = string.Format("{0} × {1}", sel.Width, sel.Height);
            Size textSize = TextRenderer.MeasureText(g, sizeText, _hintFont);
            int tx = sel.Right + 8;
            int ty = sel.Bottom + 8;
            if (tx + textSize.Width + 8 > ClientSize.Width)
            {
                tx = Math.Max(0, sel.Right - textSize.Width - 8);
            }

            if (ty + textSize.Height + 4 > ClientSize.Height)
            {
                ty = Math.Max(0, sel.Bottom - textSize.Height - 8);
            }

            g.FillRectangle(_labelBackBrush, tx, ty, textSize.Width + 8, textSize.Height + 4);
            TextRenderer.DrawText(g, sizeText, _hintFont, new Point(tx + 4, ty + 2), Color.White);
        }
        else
        {
            const string hint = "拖曳鼠标框选截图区域　·　Esc 取消";
            Size hintSize = TextRenderer.MeasureText(g, hint, _hintFont);
            int hx = (ClientSize.Width - hintSize.Width) / 2;
            int hy = Math.Max(12, ClientSize.Height / 12);
            g.FillRectangle(_labelBackBrush, hx - 10, hy - 6, hintSize.Width + 20, hintSize.Height + 12);
            TextRenderer.DrawText(g, hint, _hintFont, new Point(hx, hy), Color.White);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            Close();
            return;
        }

        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        _dragging = true;
        _start = e.Location;
        _current = e.Location;
        Trace.Log("overlay mousedown at " + e.Location + " client=" + ClientSize + " bounds=" + Bounds);
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging)
        {
            _current = e.Location;
            Invalidate();
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!_dragging)
        {
            base.OnMouseUp(e);
            return;
        }

        _dragging = false;
        if (e.Button != MouseButtons.Left)
        {
            Invalidate();
            base.OnMouseUp(e);
            return;
        }

        _current = e.Location;
        Rectangle sel = SelectionRect();
        sel.Intersect(new Rectangle(Point.Empty, _snapshot.Size));
        Trace.Log("overlay mouseup start=" + _start + " current=" + _current + " sel=" + sel);
        if (sel.Width < 2 || sel.Height < 2)
        {
            _start = Point.Empty;
            _current = Point.Empty;
            Invalidate();
            base.OnMouseUp(e);
            return;
        }

        Finish(sel);
        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            Close();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    private void Finish(Rectangle sel)
    {
        if (_done)
        {
            return;
        }

        _done = true;
        Bitmap crop = null;
        try
        {
            crop = _snapshot.Clone(sel, _snapshot.PixelFormat);
        }
        catch (Exception)
        {
            crop = null;
        }

        Hide();
        if (crop != null)
        {
            EventHandler<CapturedEventArgs> handler = Captured;
            if (handler != null)
            {
                handler(this, new CapturedEventArgs(crop));
            }
        }

        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _snapshot.Dispose();
            _dimmed.Dispose();
            _hintFont.Dispose();
            _dimBrush.Dispose();
            _labelBackBrush.Dispose();
            _borderPen.Dispose();
            _borderShadow.Dispose();
        }

        base.Dispose(disposing);
    }
}

internal sealed class PreviewForm : Form
{
    private readonly Bitmap _image;
    private readonly Label _status;
    private readonly PictureBox _box;

    internal PreviewForm(Bitmap image, bool copied)
    {
        _image = image;

        Text = string.Format("截图预览 · {0} × {1} 像素 · 原始尺寸", image.Width, image.Height);
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        ShowIcon = true;
        Icon = TrayIcon.Shared;
        KeyPreview = true;
        MinimizeBox = true;
        MinimumSize = new Size(360, 280);

        Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
        int maxWidth = Math.Max(400, work.Width - 100);
        int maxHeight = Math.Max(300, work.Height - 100);
        int width = Math.Min(maxWidth, image.Width + 28);
        int height = Math.Min(maxHeight, image.Height + 62);
        ClientSize = new Size(width, height);

        Panel scroll = new Panel();
        scroll.Dock = DockStyle.Fill;
        scroll.AutoScroll = true;
        scroll.BackColor = Color.FromArgb(38, 38, 38);

        _box = new PictureBox();
        _box.SizeMode = PictureBoxSizeMode.Normal;
        _box.Image = image;
        _box.Size = image.Size;
        _box.Location = Point.Empty;
        scroll.Controls.Add(_box);

        scroll.Resize += delegate
        {
            int x = Math.Max(0, (scroll.ClientSize.Width - image.Width) / 2);
            int y = Math.Max(0, (scroll.ClientSize.Height - image.Height) / 2);
            Point target = new Point(x, y);
            if (_box.Location != target)
            {
                _box.Location = target;
            }
        };

        _status = new Label();
        _status.Dock = DockStyle.Fill;
        _status.AutoSize = false;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.Padding = new Padding(10, 0, 10, 0);
        _status.BackColor = Color.FromArgb(245, 245, 245);
        _status.ForeColor = Color.FromArgb(55, 55, 55);
        _status.Text = copied
            ? "已复制到系统剪贴板 · 100% 像素显示，大图可滚动查看 · Esc 关闭"
            : "复制到剪贴板失败，可右键选择“复制图片”重试 · Esc 关闭";

        TableLayoutPanel layout = new TableLayoutPanel();
        layout.Dock = DockStyle.Fill;
        layout.ColumnCount = 1;
        layout.RowCount = 2;
        layout.Margin = Padding.Empty;
        layout.Padding = Padding.Empty;
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
        layout.Controls.Add(scroll, 0, 0);
        layout.Controls.Add(_status, 0, 1);
        Controls.Add(layout);

        ContextMenuStrip menu = new ContextMenuStrip();
        ToolStripMenuItem copyItem = new ToolStripMenuItem("复制图片到剪贴板 (Ctrl+C)");
        copyItem.Click += delegate { CopyToClipboard(); };
        ToolStripMenuItem saveItem = new ToolStripMenuItem("另存为 PNG...");
        saveItem.Click += delegate { SaveAsPng(); };
        menu.Items.Add(copyItem);
        menu.Items.Add(saveItem);
        ContextMenuStrip = menu;
        _box.ContextMenuStrip = menu;
    }

    private void CopyToClipboard()
    {
        string error;
        if (ClipboardWriter.TryPutImage(_image, out error))
        {
            _status.Text = "已复制到系统剪贴板 · 100% 像素显示，大图可滚动查看 · Esc 关闭";
        }
        else
        {
            _status.Text = "复制到剪贴板失败：" + (string.IsNullOrEmpty(error) ? "剪贴板被占用" : error);
        }
    }

    private void SaveAsPng()
    {
        using (SaveFileDialog dialog = new SaveFileDialog())
        {
            dialog.Filter = "PNG 图片|*.png";
            dialog.FileName = string.Format("RectSnip_{0:yyyyMMdd_HHmmss}.png", DateTime.Now);
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            try
            {
                _image.Save(dialog.FileName, ImageFormat.Png);
                _status.Text = "已保存：" + dialog.FileName;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存失败：" + ex.Message, "RectSnip",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Control && e.KeyCode == Keys.C)
        {
            CopyToClipboard();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _image.Dispose();
        }

        base.Dispose(disposing);
    }
}

internal static class Pixels
{
    /// <summary>把 32bppArgb 位图的 alpha 通道全部置为 255（屏幕截图本身不透明）。</summary>
    internal static void MakeOpaque(Bitmap bitmap)
    {
        if (bitmap == null || bitmap.PixelFormat != PixelFormat.Format32bppArgb)
        {
            return;
        }

        BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int stride = bits.Stride;
            byte[] row = new byte[stride];
            for (int y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(new IntPtr(bits.Scan0.ToInt64() + (long)y * stride), row, 0, stride);
                for (int x = 3; x < row.Length; x += 4)
                {
                    row[x] = 255;
                }

                Marshal.Copy(row, 0, new IntPtr(bits.Scan0.ToInt64() + (long)y * stride), stride);
            }
        }
        finally
        {
            bitmap.UnlockBits(bits);
        }
    }
}

internal static class ClipboardWriter
{
    internal static bool TryPutImage(Bitmap image, out string error)
    {
        error = null;
        Trace.Log("TryPutImage enter " + image.Width + "x" + image.Height + " fmt=" + image.PixelFormat);
        byte[] dib = BuildDib(image);
        Trace.Log("dib built bytes=" + dib.Length);
        byte[] png = BuildPng(image);
        Trace.Log("png built bytes=" + png.Length);

        for (int attempt = 0; attempt < 12; attempt++)
        {
            try
            {
                DataObject data = new DataObject();
                data.SetData(DataFormats.Bitmap, true, image);
                Trace.Log("set bitmap ok");
                data.SetData(DataFormats.Dib, true, dib);
                Trace.Log("set dib ok");
                data.SetData("PNG", true, new MemoryStream(png));
                Trace.Log("set png ok");
                Clipboard.SetDataObject(data, true, 10, 80);
                Trace.Log("SetDataObject ok");
                return true;
            }
            catch (ExternalException ex)
            {
                error = ex.Message;
                Trace.Log("clipboard ExternalException attempt=" + attempt + " msg=" + ex.Message);
                Thread.Sleep(60);
            }
            catch (ThreadStateException ex)
            {
                error = ex.Message;
                Trace.Log("clipboard ThreadStateException attempt=" + attempt + " msg=" + ex.Message);
                Thread.Sleep(60);
            }
        }

        return false;
    }

    private static byte[] BuildPng(Bitmap image)
    {
        using (MemoryStream stream = new MemoryStream())
        {
            image.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
    }

    private static byte[] BuildDib(Bitmap image)
    {
        int width = image.Width;
        int height = image.Height;
        int stride = width * 4;
        byte[] pixels = new byte[stride * height];

        Bitmap source = image;
        bool owned = false;
        if (source.PixelFormat != PixelFormat.Format32bppArgb)
        {
            source = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            owned = true;
            using (Graphics g = Graphics.FromImage(source))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(image, new Rectangle(0, 0, width, height), 0, 0, width, height, GraphicsUnit.Pixel);
            }
        }

        try
        {
            BitmapData bits = source.LockBits(new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                long baseAddress = bits.Scan0.ToInt64();
                for (int y = 0; y < height; y++)
                {
                    IntPtr row = new IntPtr(baseAddress + (long)(height - 1 - y) * bits.Stride);
                    Marshal.Copy(row, pixels, y * stride, stride);
                }
            }
            finally
            {
                source.UnlockBits(bits);
            }
        }
        finally
        {
            if (owned)
            {
                source.Dispose();
            }
        }

        // 屏幕内容不透明；BI_RGB 的 32 位 DIB 若带 alpha=0 会被部分程序当成全透明，统一置为不透明。
        for (int i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = 255;
        }

        byte[] header;
        using (MemoryStream stream = new MemoryStream())
        using (BinaryWriter writer = new BinaryWriter(stream))
        {
            writer.Write(40);            // biSize
            writer.Write(width);         // biWidth
            writer.Write(height);        // biHeight (正数 = 自下而上)
            writer.Write((short)1);      // biPlanes
            writer.Write((short)32);     // biBitCount
            writer.Write(0);             // biCompression = BI_RGB
            writer.Write(stride * height);// biSizeImage
            writer.Write(0);             // biXPelsPerMeter
            writer.Write(0);             // biYPelsPerMeter
            writer.Write(0);             // biClrUsed
            writer.Write(0);             // biClrImportant
            writer.Flush();
            header = stream.ToArray();
        }

        byte[] result = new byte[header.Length + pixels.Length];
        Buffer.BlockCopy(header, 0, result, 0, header.Length);
        Buffer.BlockCopy(pixels, 0, result, header.Length, pixels.Length);
        return result;
    }
}

internal static class TrayIcon
{
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    private static Icon _shared;

    internal static Icon Shared
    {
        get
        {
            if (_shared == null)
            {
                _shared = Create();
            }

            return _shared;
        }
    }

    private static Icon Create()
    {
        using (Bitmap bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (Brush fill = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                {
                    g.FillRectangle(fill, 5, 7, 22, 17);
                }

                using (Pen border = new Pen(Color.FromArgb(255, 32, 120, 216), 3F))
                {
                    g.DrawRectangle(border, 5, 7, 22, 17);
                }

                using (Pen mark = new Pen(Color.FromArgb(255, 220, 48, 48), 2F))
                {
                    g.DrawLine(mark, 16, 2, 16, 8);
                    g.DrawLine(mark, 16, 23, 16, 29);
                    g.DrawLine(mark, 2, 15, 8, 15);
                    g.DrawLine(mark, 23, 15, 29, 15);
                }
            }

            IntPtr handle = bitmap.GetHicon();
            try
            {
                using (Icon temporary = Icon.FromHandle(handle))
                {
                    return (Icon)temporary.Clone();
                }
            }
            finally
            {
                DestroyIcon(handle);
            }
        }
    }
}

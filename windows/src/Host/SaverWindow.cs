using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace AsciiSS
{
    public enum WindowKind
    {
        /// <summary>Full screen on one display, gone at the first touch of mouse or keyboard.</summary>
        Saver,
        /// <summary>The little picture inside the Screen Saver Settings dialog.</summary>
        Preview,
        /// <summary>An ordinary window, to look at it.</summary>
        Demo,
    }

    /// <summary>A window with a <see cref="SaverView"/> in it.</summary>
    public sealed class SaverWindow : NativeWindow
    {
        static readonly List<SaverWindow> Open = new List<SaverWindow>();
        static readonly Stopwatch Since = Stopwatch.StartNew();
        static Native.POINT startCursor;
        static bool cursorKnown;
        static bool leaving;

        public readonly WindowKind Kind;
        public readonly SaverView View;
        readonly IntPtr parent;

        /// <summary>Called once, on the UI thread, when a saver is dismissed or the last window closes.</summary>
        public static Action Leaving;

        SaverWindow(WindowKind kind, Config config, CreateParams cp, IntPtr parent)
        {
            Kind = kind;
            this.parent = parent;
            CreateHandle(cp);
            View = new SaverView(Handle, config) { Thumbnail = kind == WindowKind.Preview, Live = kind != WindowKind.Preview };
            Open.Add(this);
        }

        public static SaverWindow ForScreen(Rectangle bounds, Config config)
        {
            var cp = new CreateParams
            {
                Caption = Program.Title,
                ClassStyle = Native.CS_OWNDC,
                Style = Native.WS_POPUP | Native.WS_VISIBLE | Native.WS_CLIPCHILDREN | Native.WS_CLIPSIBLINGS,
                ExStyle = Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW,
                X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height,
            };
            if (!cursorKnown) cursorKnown = Native.GetCursorPos(out startCursor);
            return new SaverWindow(WindowKind.Saver, config, cp, IntPtr.Zero);
        }

        public static SaverWindow ForPreview(IntPtr parent, Config config)
        {
            Native.GetClientRect(parent, out Native.RECT rc);
            var cp = new CreateParams
            {
                Caption = "AsciiSS preview",
                ClassStyle = Native.CS_OWNDC,
                Style = Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_CLIPSIBLINGS,
                Parent = parent,
                X = 0, Y = 0, Width = rc.Right - rc.Left, Height = rc.Bottom - rc.Top,
            };
            return new SaverWindow(WindowKind.Preview, config, cp, parent);
        }

        public static SaverWindow ForDemo(Size client, Config config)
        {
            int style = Native.WS_OVERLAPPEDWINDOW | Native.WS_VISIBLE | Native.WS_CLIPCHILDREN;
            var r = new Native.RECT { Right = client.Width, Bottom = client.Height };
            Native.AdjustWindowRectEx(ref r, (uint)style, false, Native.WS_EX_APPWINDOW);
            var area = Screen.PrimaryScreen.WorkingArea;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            var cp = new CreateParams
            {
                Caption = Program.Title,
                ClassStyle = Native.CS_OWNDC | Native.CS_HREDRAW | Native.CS_VREDRAW,
                Style = style,
                ExStyle = Native.WS_EX_APPWINDOW,
                X = area.X + Math.Max((area.Width - w) / 2, 0), Y = area.Y + Math.Max((area.Height - h) / 2, 0),
                Width = w, Height = h,
            };
            return new SaverWindow(WindowKind.Demo, config, cp, IntPtr.Zero);
        }

        /// <summary>The saver goes away: every window, then the music.</summary>
        public static void Dismiss()
        {
            if (leaving) return;
            leaving = true;
            foreach (var w in Open.ToArray()) w.View.Stop();
            foreach (var w in Open.ToArray()) w.DestroyHandle();
            Open.Clear();
            Leaving?.Invoke();
        }

        bool IsInput(int msg) =>
            msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN || msg == Native.WM_LBUTTONDOWN
            || msg == Native.WM_RBUTTONDOWN || msg == Native.WM_MBUTTONDOWN || msg == Native.WM_XBUTTONDOWN
            || msg == Native.WM_MOUSEWHEEL || msg == Native.WM_MOUSEHWHEEL;

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case Native.WM_ERASEBKGND:
                    // black until the first frame is up; after that the view owns every pixel
                    if (View == null || !View.HasPresented)
                    {
                        Native.GetClientRect(Handle, out Native.RECT rc);
                        Native.FillRect(m.WParam, ref rc, Native.GetStockObject(Native.BLACK_BRUSH));
                    }
                    m.Result = (IntPtr)1;
                    return;

                case Native.WM_SETCURSOR:
                    if (Kind == WindowKind.Saver)
                    {
                        Native.SetCursor(IntPtr.Zero);
                        m.Result = (IntPtr)1;
                        return;
                    }
                    if (((int)m.LParam & 0xFFFF) == Native.HTCLIENT)
                    {
                        Native.SetCursor(Native.LoadCursor(IntPtr.Zero, Native.IDC_ARROW));
                        m.Result = (IntPtr)1;
                        return;
                    }
                    break;

                case Native.WM_SYSCOMMAND:
                    // already showing: do not let the system start a screen saver over it
                    if (Kind == WindowKind.Saver && ((int)m.WParam & 0xFFF0) == Native.SC_SCREENSAVE)
                    {
                        m.Result = IntPtr.Zero;
                        return;
                    }
                    break;

                case Native.WM_MOUSEMOVE:
                    if (Kind == WindowKind.Saver && cursorKnown && Native.GetCursorPos(out Native.POINT p))
                    {
                        if (Math.Abs(p.X - startCursor.X) > 10 || Math.Abs(p.Y - startCursor.Y) > 10) Dismiss();
                    }
                    break;

                case Native.WM_ACTIVATEAPP:
                    if (Kind == WindowKind.Saver && m.WParam == IntPtr.Zero && Since.Elapsed.TotalSeconds > 1) Dismiss();
                    break;


                case Native.WM_CLOSE:
                    if (Kind == WindowKind.Demo)
                    {
                        Close();
                        return;
                    }
                    break;

                case Native.WM_DESTROY:
                    View?.Stop();
                    Open.Remove(this);
                    if (Open.Count == 0 && !leaving)
                    {
                        leaving = true;
                        Leaving?.Invoke();
                    }
                    break;
            }

            if (Kind == WindowKind.Saver && IsInput(m.Msg))
            {
                Dismiss();
                return;
            }
            if (Kind == WindowKind.Demo && m.Msg == Native.WM_KEYDOWN && (Keys)(int)m.WParam == Keys.Escape)
            {
                Close();
                return;
            }
            base.WndProc(ref m);
        }

        public void Close()
        {
            View?.Stop();
            DestroyHandle();
        }

        /// <summary>Whether the window the preview lives in is still there.</summary>
        public bool ParentAlive => parent == IntPtr.Zero || Native.IsWindow(parent);
    }
}

// The settings panel: a page for the general settings, pages for the picture tube and
// its profiles, and a page for each animation, all laid out from the options that the
// sections list (Options.cs), with the animation running beside them as it will look.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AsciiSS
{
    public sealed class ConfigForm : Form
    {
        /// <summary>The width of a slider, a list or the like, at 96 dpi.</summary>
        const int Wide = 236;
        const string DefaultHelp = "Hold the mouse pointer over a setting to read more about it.";

        Config saved;
        readonly Config working;
        readonly TreeView tree;
        readonly Label pageTitle, pageNote, help;
        readonly Panel bodyHost;
        readonly PreviewSurface surface;
        readonly Panel previewFrame;
        readonly ComboBox previewPick;
        readonly Label previewInfo;
        readonly Button apply, resetPage;
        readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000, InitialDelay = 500 };
        readonly List<Row> rows = new List<Row>();
        readonly Timer timer = new Timer { Interval = 500 };
        readonly float aspect;
        SaverView view;
        Page current;
        bool loading;

        // the profiles, once their page is built
        ComboBox profileBox;
        Label profileState;
        Button removeProfile;

        /// <summary>Pixels at 96 dpi, in pixels on this screen.</summary>
        static readonly float DpiScale = ScreenScale();
        static int S(int px) => (int)Math.Round(px * DpiScale);
        static Padding S(int l, int t, int r, int b) => new Padding(S(l), S(t), S(r), S(b));

        static float ScreenScale()
        {
            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(g.DpiX / 96f, 1f);
            }
            catch
            {
                return 1f;
            }
        }

        /// <summary>A page of the panel, made the first time it is shown.</summary>
        sealed class Page
        {
            public string Title, Note;
            public Animation Anim;
            public Func<Control> Build;
            /// <summary>Back to how the program comes, for what the page shows.</summary>
            public Action Reset;
            public Control Body;
            public readonly List<Row> Rows = new List<Row>();
        }

        /// <summary>The controls of one option.</summary>
        sealed class Row
        {
            public Option Option;
            public Values Values;
            public Control[] Parts;
            /// <summary>Puts the value into the controls.</summary>
            public Action Show;

            public void Enable()
            {
                bool on = Option.EnabledWhen == null || Option.EnabledWhen(Values);
                foreach (var p in Parts) if (p != null) p.Enabled = on;
            }
        }

        public ConfigForm()
        {
            Text = Program.Title + " – Settings";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(S(1120), S(660));
            MinimumSize = new Size(S(940), S(560));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            saved = Config.Load();
            working = saved.Clone();
            var screen = Screen.PrimaryScreen.Bounds;
            aspect = screen.Height > 0 ? (float)screen.Width / screen.Height : 16f / 9;

            // the pages, in a tree on the left
            tree = new TreeView
            {
                Dock = DockStyle.Fill, HideSelection = false, FullRowSelect = true, ShowLines = false,
                ItemHeight = S(26), Margin = S(0, 0, 0, 0),
            };
            var generalNode = Add(tree.Nodes, "General", new Page
            {
                Title = "General",
                Note = "What the screen saver shows.",
                Build = () => Stack(Options(current, working.General, working.General.Section.Options), About()),
                Reset = () => Reset(working.General, working.General.Section.Options),
            });
            var tubeNode = Add(tree.Nodes, "Picture tube", new Page
            {
                Title = "Picture tube",
                Note = "The picture tube lays bloom, burn-in, noise, scanlines and more from old monitors over the animation. "
                    + "It applies to every animation. Pick a profile to start from, then fine-tune it on the pages below.",
                Build = ProfilesPage,
                Reset = () => Reset(working.Tube, working.Tube.Section.Options),
            });
            var notes = new Dictionary<string, string>
            {
                [Tube.Effects] = "Light, noise and interference, as on an old picture tube.",
                [Tube.Screen] = "Brightness, contrast, the pattern the screen is drawn in, and the frame around it.",
                [Tube.Colours] = "With Color at the far left the screen has a single color, like an old green or amber monitor.",
                [Tube.Letters] = "How the characters are drawn. Larger characters mean fewer of them on the screen.",
                [Tube.Speed] = "How much work the graphics card is given. These settings are not part of the profiles.",
            };
            foreach (string name in Tube.Section.Pages)
            {
                var opts = Tube.Section.Options.Where(o => o.Page == name).ToList();
                Add(tubeNode.Nodes, name, new Page
                {
                    Title = name,
                    Note = notes.TryGetValue(name, out string n) ? n : null,
                    Build = () => Options(current, working.Tube, opts),
                    Reset = () => Reset(working.Tube, opts),
                });
            }
            var animNode = Add(tree.Nodes, "Animations", new Page
            {
                Title = "Animations",
                Note = "Each animation has its own settings, on a page of its own.",
                Build = AnimationsPage,
                Reset = () =>
                {
                    foreach (var a in Animation.All) Reset(working.Of(a), a.Section.Options);
                },
            });
            foreach (var a in Animation.All)
            {
                var anim = a;
                Add(animNode.Nodes, a.Name, new Page
                {
                    Title = a.Name,
                    Note = a.Description,
                    Anim = a,
                    Build = () => anim.Options.Count > 0
                        ? Options(current, working.Of(anim), anim.Options)
                        : new Label { Text = "This animation has no settings of its own.", AutoSize = true },
                    Reset = () => Reset(working.Of(anim), anim.Options),
                });
            }
            tree.ExpandAll();
            tree.AfterSelect += (s, e) => ShowPage(e.Node?.Tag as Page);

            // the page in the middle: a title, the options, and what the one under the mouse is for
            pageTitle = new Label
            {
                AutoSize = true, Dock = DockStyle.Top, Font = new Font(Font.FontFamily, Font.Size * 1.45f, FontStyle.Bold),
                Padding = S(0, 0, 0, 4),
            };
            pageNote = new Label { AutoSize = true, Dock = DockStyle.Top, ForeColor = SystemColors.GrayText, Padding = S(0, 0, 0, 12) };
            bodyHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            help = new Label
            {
                Dock = DockStyle.Bottom, AutoSize = false, Height = S(64), ForeColor = SystemColors.GrayText,
                Padding = S(0, 8, 0, 0), Text = DefaultHelp,
            };
            var line = new Label { Dock = DockStyle.Bottom, Height = 1, BackColor = SystemColors.ControlLight };
            var pageArea = new Panel { Dock = DockStyle.Fill, Padding = S(20, 0, 20, 0) };
            pageArea.Controls.Add(bodyHost);
            pageArea.Controls.Add(pageNote);
            pageArea.Controls.Add(pageTitle);
            pageArea.Controls.Add(line);
            pageArea.Controls.Add(help);
            pageArea.Resize += (s, e) => Wrap();

            // the animation as it will look, on the right
            int pw = S(420);
            surface = new PreviewSurface { Dock = DockStyle.Fill, AccessibleName = "Preview", AccessibleRole = AccessibleRole.Animation };
            previewFrame = new Panel { Size = new Size(pw, (int)Math.Round(pw / aspect)), BackColor = Color.Black, Margin = S(0, 4, 0, 8) };
            previewFrame.Controls.Add(surface);
            previewPick = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(200), Anchor = AnchorStyles.Left, AccessibleName = "Show in the preview" };
            foreach (var a in Animation.All) previewPick.Items.Add(a.Name);
            previewPick.SelectedIndex = Math.Max(Animation.All.ToList().IndexOf(Animation.Find(working.General.Text("animation")) ?? Animation.All[0]), 0);
            previewPick.SelectedIndexChanged += (s, e) =>
            {
                if (view != null && previewPick.SelectedIndex >= 0) view.Pin = Animation.All[previewPick.SelectedIndex].Id;
            };
            var pickRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            pickRow.Controls.Add(new Label { Text = "Show", AutoSize = true, Anchor = AnchorStyles.Left, Margin = S(0, 6, 8, 0) });
            pickRow.Controls.Add(previewPick);
            previewInfo = new Label
            {
                AutoSize = true, MaximumSize = new Size(pw, 0), ForeColor = SystemColors.GrayText, Margin = S(0, 10, 0, 0),
                Text = "This is how it looks with the settings in the panel, even before you save them. "
                    + "The screen is scaled down, so the characters are smaller than they will be.",
            };
            var trial = new Button { Text = "Try full screen", AutoSize = true, Margin = S(0, 14, 0, 0), Padding = S(8, 2, 8, 2) };
            tips.SetToolTip(trial, "Shows the screen saver with the settings in the panel. Move the mouse or press a key to stop.");
            trial.Click += (s, e) => Trial();
            var previewArea = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
            previewArea.Controls.Add(new Label { Text = "Preview", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = S(0, 4, 0, 4) });
            previewArea.Controls.Add(previewFrame);
            previewArea.Controls.Add(pickRow);
            previewArea.Controls.Add(previewInfo);
            previewArea.Controls.Add(trial);

            // the buttons along the bottom
            resetPage = new Button { Text = "Defaults", AutoSize = true, MinimumSize = new Size(S(110), 0) };
            tips.SetToolTip(resetPage, "Puts the settings on this page back as they were to begin with.");
            resetPage.Click += (s, e) =>
            {
                current?.Reset?.Invoke();
                Refill();
                Changed();
            };
            var ok = new Button { Text = "OK", AutoSize = true, MinimumSize = new Size(S(88), 0) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(S(88), 0) };
            apply = new Button { Text = "Apply", AutoSize = true, MinimumSize = new Size(S(88), 0), Enabled = false };
            ok.Click += (s, e) =>
            {
                Save();
                DialogResult = DialogResult.OK;
                Close();
            };
            apply.Click += (s, e) => Save();
            var left = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Left, WrapContents = false, Margin = Padding.Empty };
            left.Controls.Add(resetPage);
            var right = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
            right.Controls.Add(apply);
            right.Controls.Add(cancel);
            right.Controls.Add(ok);
            var bottom = new Panel { Dock = DockStyle.Fill, Height = S(40), Margin = S(0, 12, 0, 0) };
            bottom.Controls.Add(left);
            bottom.Controls.Add(right);
            AcceptButton = ok;
            CancelButton = cancel;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Padding = S(12, 12, 12, 10) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(190)));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, pw + S(4)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(46)));
            root.Controls.Add(tree, 0, 0);
            root.Controls.Add(pageArea, 1, 0);
            root.Controls.Add(previewArea, 2, 0);
            root.Controls.Add(bottom, 0, 1);
            root.SetColumnSpan(bottom, 3);
            Controls.Add(root);

            tree.SelectedNode = generalNode;
            timer.Tick += (s, e) => Tell();
        }

        /// <summary>Shows the page with this name, if there is one.</summary>
        public void Open(string name)
        {
            TreeNode Look(TreeNodeCollection nodes)
            {
                foreach (TreeNode n in nodes)
                {
                    if (string.Equals(n.Text, name, StringComparison.CurrentCultureIgnoreCase)) return n;
                    var x = Look(n.Nodes);
                    if (x != null) return x;
                }
                return null;
            }
            var node = Look(tree.Nodes);
            if (node != null) tree.SelectedNode = node;
        }

        static TreeNode Add(TreeNodeCollection into, string text, Page page)
        {
            var node = into.Add(text);
            node.Tag = page;
            return node;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Wrap();
            view = new SaverView(surface.Handle, working.Clone())
            {
                Pin = Animation.All[Math.Max(previewPick.SelectedIndex, 0)].Id,
                Live = false,
                CopyOut = true,
            };
            view.Start();
            timer.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            view?.Stop();
            view = null;
            base.OnFormClosed(e);
        }

        void ShowPage(Page p)
        {
            if (p == null) return;
            current = p;
            pageTitle.Text = p.Title;
            pageNote.Text = p.Note ?? "";
            pageNote.Visible = !string.IsNullOrEmpty(p.Note);
            if (p.Body == null)
            {
                loading = true;
                try
                {
                    p.Body = p.Build();
                }
                finally
                {
                    loading = false;
                }
                p.Body.Location = Point.Empty;
            }
            bodyHost.SuspendLayout();
            bodyHost.Controls.Clear();
            bodyHost.Controls.Add(p.Body);
            bodyHost.AutoScrollPosition = Point.Empty;
            bodyHost.ResumeLayout();
            Refill();
            help.Text = DefaultHelp;
            resetPage.Enabled = p.Reset != null;
            if (p.Anim != null) previewPick.SelectedIndex = Animation.All.ToList().IndexOf(p.Anim);
            Wrap();
        }

        /// <summary>Long lines of text broken to the width of the page.</summary>
        void Wrap()
        {
            int w = Math.Max(bodyHost.ClientSize.Width - S(8), S(200));
            pageNote.MaximumSize = new Size(w, 0);
            if (current?.Body != null)
            {
                foreach (var l in Descendants(current.Body).OfType<Label>().Where(l => l.Tag as string == "wrap"))
                {
                    l.MaximumSize = new Size(Math.Max(w - l.Left - S(12), S(160)), 0);
                }
            }
        }

        static IEnumerable<Control> Descendants(Control c)
        {
            foreach (Control x in c.Controls)
            {
                yield return x;
                foreach (var y in Descendants(x)) yield return y;
            }
        }

        // pages of options, laid out from what the options are

        static Control Stack(params Control[] parts)
        {
            var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Padding.Empty };
            foreach (var p in parts) f.Controls.Add(p);
            return f;
        }

        Control Options(Page page, Values values, IEnumerable<Option> options)
        {
            var t = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            string group = null;
            foreach (var o in options)
            {
                if (o.Group != null && o.Group != group)
                {
                    group = o.Group;
                    var heading = new Label { Text = group, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = S(3, 16, 3, 4) };
                    Put(t, heading, null, null, span: true);
                }
                var row = new Row { Option = o, Values = values };
                switch (o)
                {
                    case Slider s: SliderRow(t, row, s); break;
                    case Toggle _: ToggleRow(t, row); break;
                    case Choice c: ChoiceRow(t, row, c); break;
                    case ColorOption _: ColourRow(t, row); break;
                    case FontOption _: FontRow(t, row); break;
                    case CustomOption k: CustomRow(t, row, k); break;
                }
                // for screen readers: the control by the setting's name
                foreach (var part in row.Parts.Where(p => p != null && !(p is Label)))
                {
                    if (part.AccessibleName == null) part.AccessibleName = o.Label;
                    if (part is TrackBar) part.AccessibleRole = AccessibleRole.Slider;
                    if (o.Help != null) part.AccessibleDescription = o.Help;
                }
                foreach (var part in row.Parts.Where(p => p != null))
                {
                    part.MouseEnter += (s, e) => Explain(o);
                    part.Enter += (s, e) => Explain(o);
                    if (o.Help != null) tips.SetToolTip(part, o.Help);
                }
                rows.Add(row);
                page.Rows.Add(row);
            }
            return t;
        }

        void Explain(Option o) => help.Text = o.Help != null ? o.Label + ": " + o.Help : o.Label;

        static void Put(TableLayoutPanel t, Control a, Control b, Control c, bool span = false)
        {
            int r = t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (a != null) t.Controls.Add(a, 0, r);
            if (span && a != null) t.SetColumnSpan(a, 3);
            if (b != null) t.Controls.Add(b, 1, r);
            if (c != null) t.Controls.Add(c, 2, r);
        }

        Label RowLabel(string text) => new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = S(3, 3, 16, 3) };

        void SliderRow(TableLayoutPanel t, Row row, Slider s)
        {
            int n = s.Step > 0 ? Math.Max((int)Math.Round((s.Max - s.Min) / s.Step), 1) : 100;
            var label = RowLabel(s.Label);
            var bar = new TrackBar
            {
                Minimum = 0, Maximum = n, SmallChange = 1, LargeChange = Math.Max(n / 10, 1), TickStyle = TickStyle.None,
                AutoSize = false, Size = new Size(S(Wide), S(28)), Anchor = AnchorStyles.Left, Margin = S(0, 2, 0, 0),
            };
            var value = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText, Margin = S(6, 3, 3, 3) };
            Control marks = s.Low != null ? Marks(s.Low, s.High) : null;
            void Say(float v) => value.Text = s.Low == null ? s.Text(v) : "";
            bar.ValueChanged += (o, e) =>
            {
                if (loading) return;
                float v = s.Min + (s.Max - s.Min) * bar.Value / n;
                row.Values.Set(s.Key, v);
                Say(v);
                Changed();
            };
            row.Show = () =>
            {
                float v = row.Values.Float(s.Key);
                bar.Value = Math.Min(Math.Max((int)Math.Round((v - s.Min) / (s.Max - s.Min) * n), 0), n);
                Say(v);
            };
            Put(t, label, bar, value);
            if (marks != null) Put(t, null, marks, null);
            row.Parts = new[] { label, bar, value, marks };
        }

        /// <summary>What the ends of a slider stand for.</summary>
        Control Marks(string low, string high)
        {
            var marks = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Size = new Size(S(Wide), S(18)), Margin = S(0, 0, 0, 6) };
            marks.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            marks.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            Label Mark(string text, ContentAlignment align) => new Label
            {
                Text = text, AutoSize = false, Dock = DockStyle.Fill, TextAlign = align, ForeColor = SystemColors.GrayText,
                Font = new Font(Font.FontFamily, Font.Size * 0.88f), Margin = S(8, 0, 8, 0),
            };
            marks.Controls.Add(Mark(low, ContentAlignment.TopLeft), 0, 0);
            marks.Controls.Add(Mark(high, ContentAlignment.TopRight), 1, 0);
            return marks;
        }

        void ToggleRow(TableLayoutPanel t, Row row)
        {
            var box = new CheckBox { Text = row.Option.Label, AutoSize = true, Margin = S(3, 7, 3, 7) };
            box.CheckedChanged += (s, e) =>
            {
                if (loading) return;
                row.Values.Set(row.Option.Key, box.Checked);
                Changed();
            };
            row.Show = () => box.Checked = row.Values.Bool(row.Option.Key);
            Put(t, box, null, null, span: true);
            row.Parts = new Control[] { box };
        }

        void ChoiceRow(TableLayoutPanel t, Row row, Choice c)
        {
            var label = RowLabel(c.Label);
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(Wide), Anchor = AnchorStyles.Left, Margin = S(3, 5, 3, 5) };
            foreach (var item in c.Items) combo.Items.Add(item.Label);
            combo.SelectedIndexChanged += (s, e) =>
            {
                if (loading || combo.SelectedIndex < 0) return;
                row.Values.Set(c.Key, c.Items[combo.SelectedIndex].Key);
                Changed();
            };
            row.Show = () => combo.SelectedIndex = Array.FindIndex(c.Items, i => i.Key == row.Values.Text(c.Key));
            Put(t, label, combo, null);
            row.Parts = new Control[] { label, combo };
        }

        void ColourRow(TableLayoutPanel t, Row row)
        {
            string key = row.Option.Key;
            var label = RowLabel(row.Option.Label);
            var swatch = new Button { Size = new Size(S(76), S(26)), FlatStyle = FlatStyle.Flat, Anchor = AnchorStyles.Left, Margin = S(3, 4, 3, 4) };
            swatch.FlatAppearance.BorderColor = SystemColors.ControlDarkDark;
            var hex = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText, Margin = S(6, 3, 3, 3) };
            swatch.Click += (s, e) =>
            {
                using (var d = new ColorDialog { Color = row.Values.Color(key), FullOpen = true, AnyColor = true })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    row.Values.Set(key, Color.FromArgb(255, d.Color));
                    row.Show();
                    Changed();
                }
            };
            row.Show = () =>
            {
                Color c = row.Values.Color(key);
                swatch.BackColor = c;
                hex.Text = ColorOption.Hex(c);
            };
            Put(t, label, swatch, hex);
            row.Parts = new Control[] { label, swatch, hex };
        }

        void FontRow(TableLayoutPanel t, Row row)
        {
            string key = row.Option.Key;
            var label = RowLabel(row.Option.Label);
            var combo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList, Width = S(Wide), Anchor = AnchorStyles.Left, Margin = S(3, 5, 3, 5),
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = S(22), MaxDropDownItems = 16,
            };
            Cursor = Cursors.WaitCursor;
            foreach (string f in GlyphAtlas.Monospace().OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)) combo.Items.Add(f);
            Cursor = Cursors.Default;
            // each typeface in its own letters
            var faces = new Dictionary<string, Font>();
            combo.DrawItem += (s, e) =>
            {
                e.DrawBackground();
                if (e.Index < 0) return;
                string name = (string)combo.Items[e.Index];
                if (!faces.TryGetValue(name, out Font f))
                {
                    try { f = new Font(name, Font.Size); } catch { f = Font; }
                    faces[name] = f;
                }
                TextRenderer.DrawText(e.Graphics, name, f, e.Bounds, (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : combo.ForeColor,
                                      TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            combo.SelectedIndexChanged += (s, e) =>
            {
                if (loading || combo.SelectedItem == null) return;
                row.Values.Set(key, (string)combo.SelectedItem);
                Changed();
            };
            row.Show = () =>
            {
                string v = row.Values.Text(key);
                if (!combo.Items.Contains(v)) combo.Items.Insert(0, v);
                combo.SelectedItem = v;
            };
            Put(t, label, combo, null);
            row.Parts = new Control[] { label, combo };
        }

        /// <summary>The control for an option that has one of its own, by its section and key.</summary>
        static Func<Values, Action, (Control Control, Action Show)> Maker(Values v, CustomOption k)
        {
            if (v.Section.Id == "shadertoy" && k.Key == "shader") return Shadertoy.ShaderPicker.Make;
            throw new InvalidOperationException("no control for " + v.Section.Id + "." + k.Key);
        }

        /// <summary>An option with a control its animation makes, across the page.</summary>
        void CustomRow(TableLayoutPanel t, Row row, CustomOption k)
        {
            var (control, show) = Maker(row.Values, k)(row.Values, () =>
            {
                if (!loading) Changed();
            });
            Put(t, control, null, null, span: true);
            row.Show = show;
            row.Parts = new[] { control };
        }

        static void Reset(Values v, IEnumerable<Option> options)
        {
            foreach (var o in options) v.Set(o.Key, o.Default);
        }

        /// <summary>Every control from the settings as they are, and greyed out where it means nothing.</summary>
        void Refill()
        {
            loading = true;
            try
            {
                foreach (var r in rows)
                {
                    r.Show();
                    r.Enable();
                }
            }
            finally
            {
                loading = false;
            }
            ShowProfile();
        }

        /// <summary>A setting changed in the panel: grey out what it turns off, and show it in the preview.</summary>
        void Changed()
        {
            foreach (var r in rows) r.Enable();
            if (view != null) view.Config = working.Clone();
            apply.Enabled = !Same(working, saved);
            ShowProfile();
            // choosing an animation on the general page shows it
            var a = Animation.Find(working.General.Text("animation"));
            if (a != null && current?.Rows.Any(r => r.Values == working.General) == true) previewPick.SelectedIndex = Animation.All.ToList().IndexOf(a);
        }

        static bool Same(Config a, Config b) => a.All.Zip(b.All, (x, y) => x.SameAs(y)).All(t => t);

        void Save()
        {
            working.Save();
            saved = working.Clone();
            apply.Enabled = false;
        }

        /// <summary>A word under the preview when the graphics card cannot draw the picture tube.</summary>
        void Tell()
        {
            string r = view?.RendererName;
            if (r == null || !view.HasPresented) return;
            Log.Write("preview: " + r);
            if (r == "CPU" || r.Contains("no picture tube"))
            {
                previewInfo.Text = "The graphics card cannot draw the picture tube, so the animation is shown without its effects.";
                timer.Stop();
            }
            else if (r.Contains("picture tube"))
            {
                timer.Stop();
            }
        }

        /// <summary>The screen saver itself, full screen, with the settings in the panel (saved or not).</summary>
        void Trial()
        {
            var basis = Config.Load();
            var args = new List<string> { "/s" };
            foreach (var (w, b) in working.All.Zip(basis.All, (w, b) => (w, b)))
            {
                foreach (var o in w.Section.Options)
                {
                    string now = o.Write(w.Get(o.Key));
                    if (now != o.Write(b.Get(o.Key))) args.Add("/set " + Quote(w.Section.Id + "." + o.Key + "=" + now));
                }
            }
            if (Animation.Find(working.General.Text("animation")) == null && current?.Anim != null)
            {
                // on an animation's page, try that one
                args.Add("/anim " + current.Anim.Id);
            }
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, string.Join(" ", args)) { UseShellExecute = false });
            }
            catch (Exception e)
            {
                MessageBox.Show(this, "Could not start the screen saver: " + e.Message, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        static string Quote(string s) => s.IndexOfAny(new[] { ' ', '\t', '"' }) >= 0 ? "\"" + s.Replace("\"", "\\\"") + "\"" : s;

        // the general page's end, and the pages without options of their own

        Control About()
        {
            var text = new Label
            {
                AutoSize = true, Tag = "wrap", ForeColor = SystemColors.GrayText, Margin = S(3, 28, 3, 3),
                Text = Program.Title + " " + Application.ProductVersion.Split('+')[0] + "\n\n"
                    + "The reef comes from ASCII Reef by a0s (MIT license), with its music. The picture tube is modeled on "
                    + "the settings of cool-retro-term by Filippo Scognamiglio, but uses none of its code. "
                    + "The curved screen is left out on purpose, as is what belongs only to a terminal window.",
            };
            return text;
        }

        Control AnimationsPage()
        {
            var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Margin = Padding.Empty };
            foreach (var a in Animation.All)
            {
                var anim = a;
                var name = new LinkLabel { Text = a.Name, AutoSize = true, Font = new Font(Font.FontFamily, Font.Size * 1.1f, FontStyle.Bold), Margin = S(3, 8, 3, 2) };
                name.LinkClicked += (s, e) => tree.SelectedNode = Find(tree.Nodes, anim);
                var about = new Label { Text = a.Description, AutoSize = true, Tag = "wrap", Margin = S(3, 0, 3, 8) };
                t.Controls.Add(name);
                t.Controls.Add(about);
            }
            return t;
        }

        static TreeNode Find(TreeNodeCollection nodes, Animation a)
        {
            foreach (TreeNode n in nodes)
            {
                if ((n.Tag as Page)?.Anim == a) return n;
                var x = Find(n.Nodes, a);
                if (x != null) return x;
            }
            return null;
        }

        // the picture tube's profiles

        Control ProfilesPage()
        {
            var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = Padding.Empty };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            profileBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(Wide), Margin = S(3, 5, 3, 5), MaxDropDownItems = 20, AccessibleName = "Profile" };
            profileState = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Anchor = AnchorStyles.Left, Margin = S(8, 3, 3, 3) };
            profileBox.SelectionChangeCommitted += (s, e) =>
            {
                if (!(profileBox.SelectedItem is Profile p)) return;
                p.ApplyTo(working.Tube);
                Refill();
                Changed();
            };
            var label = RowLabel("Profile");
            tips.SetToolTip(profileBox, "Ready-made settings for the picture tube. Pick one to use it, then change what you like on the pages below.");

            Button Small(string text, Action act)
            {
                var b = new Button { Text = text, AutoSize = true, Margin = S(0, 0, 6, 0), Padding = S(6, 0, 6, 0) };
                b.Click += (s, e) => act();
                return b;
            }
            removeProfile = Small("Remove", RemoveProfile);
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = S(3, 8, 3, 3) };
            buttons.Controls.Add(Small("Save as …", SaveProfile));
            buttons.Controls.Add(removeProfile);
            buttons.Controls.Add(Small("Import …", ImportProfile));
            buttons.Controls.Add(Small("Export …", ExportProfile));

            var pick = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            pick.Controls.Add(profileBox);
            pick.Controls.Add(profileState);
            t.Controls.Add(label, 0, 0);
            t.Controls.Add(pick, 1, 0);
            t.Controls.Add(buttons, 1, 1);
            var note = new Label
            {
                AutoSize = true, Tag = "wrap", ForeColor = SystemColors.GrayText, Margin = S(3, 24, 3, 3),
                Text = "Your own profiles are saved at once, and can be exported to a file and imported on another computer. "
                    + "The settings under Performance are not part of the profiles.\n\n"
                    + "The picture tube is drawn by the graphics card. The small picture in Windows' Screen Saver Settings "
                    + "is shown without the effects.",
            };
            t.Controls.Add(note, 0, 2);
            t.SetColumnSpan(note, 2);
            FillProfiles();
            return t;
        }

        static IEnumerable<Profile> AllProfiles() => Profile.BuiltIns.Concat(Profile.Users());

        void FillProfiles()
        {
            if (profileBox == null) return;
            profileBox.Items.Clear();
            foreach (var p in AllProfiles()) profileBox.Items.Add(p);
            ShowProfile();
        }

        bool Matches(Profile p)
        {
            var v = working.Tube.Clone();
            p.ApplyTo(v);
            return v.SameAs(working.Tube);
        }

        /// <summary>The profile the picture tube is set to, if any.</summary>
        void ShowProfile()
        {
            if (profileBox == null) return;
            var match = profileBox.Items.Cast<Profile>().FirstOrDefault(Matches);
            profileBox.SelectedItem = match;
            profileState.Text = match == null ? "changed" : "";
            removeProfile.Enabled = match != null && !match.BuiltIn;
        }

        void SaveProfile()
        {
            var match = profileBox.SelectedItem as Profile;
            string name = AskName("Save profile", "Name of the profile:", match != null && !match.BuiltIn ? match.Name : "");
            if (name == null) return;
            if (Profile.BuiltIns.Any(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase)))
            {
                MessageBox.Show(this, "\"" + name + "\" is one of the ready-made profiles. Choose another name.", Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (Profile.Users().Any(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase))
                && MessageBox.Show(this, "There is already a profile called \"" + name + "\". Do you want to replace it?", Program.Title,
                                   MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
            try
            {
                Profile.Of(name, working.Tube).SaveAsUser();
            }
            catch (Exception e)
            {
                MessageBox.Show(this, "Could not save the profile: " + e.Message, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            FillProfiles();
        }

        void RemoveProfile()
        {
            if (!(profileBox.SelectedItem is Profile p) || p.BuiltIn) return;
            if (MessageBox.Show(this, "Remove the profile \"" + p.Name + "\"? The settings in the panel do not change.", Program.Title,
                                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
            Profile.RemoveUser(p.Name);
            FillProfiles();
        }

        void ImportProfile()
        {
            using (var d = new OpenFileDialog { Filter = "Picture tube profile (*.json)|*.json|All files (*.*)|*.*", Title = "Import profile" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var p = Profile.FromJson(File.ReadAllText(d.FileName));
                    if (Profile.BuiltIns.Any(b => string.Equals(b.Name, p.Name, StringComparison.CurrentCultureIgnoreCase))) p.Name += " (imported)";
                    p.SaveAsUser();
                    p.ApplyTo(working.Tube);
                    FillProfiles();
                    Refill();
                    Changed();
                }
                catch (Exception e)
                {
                    MessageBox.Show(this, "Could not import the profile: " + e.Message, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        void ExportProfile()
        {
            string name = (profileBox.SelectedItem as Profile)?.Name ?? "My profile";
            using (var d = new SaveFileDialog
            {
                Filter = "Picture tube profile (*.json)|*.json", Title = "Export profile", DefaultExt = "json",
                FileName = string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ".json",
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(d.FileName, Profile.Of(Path.GetFileNameWithoutExtension(d.FileName), working.Tube).ToJson());
                }
                catch (Exception e)
                {
                    MessageBox.Show(this, "Could not save the file: " + e.Message, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        /// <summary>A name from the user, or null.</summary>
        string AskName(string title, string prompt, string initial)
        {
            using (var f = new Form
            {
                Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.None, Font = Font,
            })
            {
                var box = new TextBox { Text = initial, Width = S(300), Margin = S(0, 6, 0, 12) };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = new Size(S(88), 0) };
                var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(S(88), 0) };
                var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
                buttons.Controls.Add(cancel);
                buttons.Controls.Add(ok);
                var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Location = new Point(S(14), S(14)) };
                t.Controls.Add(new Label { Text = prompt, AutoSize = true });
                t.Controls.Add(box);
                t.Controls.Add(buttons);
                f.Controls.Add(t);
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                f.Load += (s, e) =>
                {
                    Size want = t.GetPreferredSize(Size.Empty);
                    f.ClientSize = new Size(want.Width + S(28), want.Height + S(28));
                };
                if (f.ShowDialog(this) != DialogResult.OK) return null;
                string name = box.Text.Trim();
                foreach (char c in "\\/:*?\"<>|") name = name.Replace(c.ToString(), "");
                return name.Length > 0 ? name : null;
            }
        }

        /// <summary>A window the preview draws in by itself, from its own thread.</summary>
        sealed class PreviewSurface : Control
        {
            public PreviewSurface()
            {
                SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
                SetStyle(ControlStyles.Selectable, false);
                BackColor = Color.Black;
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ClassStyle |= Native.CS_OWNDC;
                    return cp;
                }
            }

            protected override void OnPaintBackground(PaintEventArgs e) { }
            protected override void OnPaint(PaintEventArgs e) { }
        }
    }
}

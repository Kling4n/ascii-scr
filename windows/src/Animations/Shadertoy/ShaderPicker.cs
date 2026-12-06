// The shader setting in the settings panel: the list of shaders, what is known about the
// one chosen, and buttons to add more (from Shadertoy with an API key, as pasted code, or
// from a file), take one away and open the folder they are kept in.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AsciiSS.Shadertoy
{
    static class ShaderPicker
    {
        static readonly float scale = ScreenScale();
        static int S(int px) => (int)Math.Round(px * scale);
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

        /// <summary>A shader as the list shows it.</summary>
        sealed class Item
        {
            public Shader Shader;
            public override string ToString() =>
                Shader.BuiltIn ? Shader.Name + "  (built in)"
                : Shader.Author.Length > 0 ? Shader.Name + "  – " + Shader.Author : Shader.Name;
        }

        public static (Control Control, Action Show) Make(Values values, Action changed)
        {
            // as narrow as the other settings: the list, the buttons under it, then what is known
            const int width = 380;
            var panel = new TableLayoutPanel
            {
                ColumnCount = 1, RowCount = 4, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = S(3, 6, 3, 10),
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var title = new Label { Text = "Shader", AutoSize = true, Margin = S(3, 3, 3, 4) };
            var list = new ListBox { Size = new Size(S(width), S(150)), IntegralHeight = false, Margin = S(3, 0, 3, 6), AccessibleName = "Shader" };
            var info = new Label { AutoSize = true, MaximumSize = new Size(S(width), 0), Margin = S(3, 4, 3, 0), ForeColor = SystemColors.GrayText };
            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = true,
                MaximumSize = new Size(S(width + 6), 0), Margin = S(0, 0, 0, 0),
            };
            Button Btn(string text)
            {
                var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(0, S(28)), Margin = S(3, 0, 3, 6) };
                buttons.Controls.Add(b);
                return b;
            }
            var fetch = Btn("Fetch from Shadertoy …");
            var paste = Btn("Paste code …");
            var import = Btn("Import file …");
            var remove = Btn("Remove");
            var folder = Btn("Open the folder");
            panel.Controls.Add(title, 0, 0);
            panel.Controls.Add(list, 0, 1);
            panel.Controls.Add(buttons, 0, 2);
            panel.Controls.Add(info, 0, 3);

            bool filling = false;
            string shownStatus = null;
            Shader Chosen() => (list.SelectedItem as Item)?.Shader;

            void Describe()
            {
                var s = Chosen();
                remove.Enabled = s != null && !s.BuiltIn;
                if (s == null)
                {
                    info.Text = "";
                    return;
                }
                var lines = new List<string>();
                // the built-ins say "comes with the screen saver" as their origin; those by others say where they are from
                bool borrowed = s.BuiltIn && s.Origin.StartsWith("shadertoy.com", StringComparison.OrdinalIgnoreCase);
                string from = s.BuiltIn && !borrowed ? "Comes with the screen saver." : s.Origin.Length > 0 ? "From " + s.Origin + "." : "";
                if (s.Author.Length > 0 && (!s.BuiltIn || borrowed)) from = "By " + s.Author + (s.Origin.Length > 0 ? ", from " + s.Origin : "") + ".";
                if (borrowed) from = from.TrimEnd('.') + ". Comes with the screen saver.";
                if (from.Length > 0) lines.Add(from);
                if (s.Description.Length > 0)
                {
                    string d = s.Description.Replace("\r", " ").Replace("\n", " ").Trim();
                    lines.Add(d.Length > 220 ? d.Substring(0, 217) + " …" : d);
                }
                int buffers = s.Buffers.Count();
                if (buffers > 0) lines.Add(buffers == 1 ? "Drawn in two steps (a buffer and the picture)." : "Drawn in " + (buffers + 1) + " steps (" + buffers + " buffers and the picture).");
                var missing = Library.MissingMedia(s);
                if (missing.Count > 0)
                {
                    lines.Add("Missing " + (missing.Count == 1 ? "a texture" : missing.Count + " textures") + " (noise shows instead): "
                        + string.Join(", ", missing.Select(Path.GetFileName)) + ". Put the files in the media folder in the shader folder.");
                }
                var odd = s.Unsupported.ToList();
                if (odd.Count > 0) lines.Add("Reads " + string.Join(", ", odd) + ", which there is none of here; those channels are black.");
                ShaderScene.Status.TryGetValue(s.Id, out shownStatus);
                if (shownStatus != null) lines.Add("Could not be run last time:\n" + shownStatus);
                info.Text = string.Join("\n", lines);
                info.ForeColor = shownStatus != null ? Color.Firebrick : SystemColors.GrayText;
            }

            void Fill()
            {
                filling = true;
                try
                {
                    string id = values.Text("shader");
                    list.BeginUpdate();
                    list.Items.Clear();
                    int at = -1;
                    foreach (var s in Library.All())
                    {
                        int i = list.Items.Add(new Item { Shader = s });
                        if (string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase)) at = i;
                    }
                    list.EndUpdate();
                    list.SelectedIndex = at;
                }
                finally
                {
                    filling = false;
                }
                Describe();
            }

            void Choose(string id)
            {
                values.Set("shader", id);
                Fill();
                changed();
            }

            list.SelectedIndexChanged += (o, e) =>
            {
                if (filling) return;
                var s = Chosen();
                if (s != null) values.Set("shader", s.Id);
                Describe();
                changed();
            };

            fetch.Click += (o, e) =>
            {
                string id = FetchDialog(panel.FindForm());
                if (id != null) Choose(id);
            };
            paste.Click += (o, e) =>
            {
                string id = PasteDialog(panel.FindForm());
                if (id != null) Choose(id);
            };
            import.Click += (o, e) =>
            {
                using (var d = new OpenFileDialog
                {
                    Title = "Import shader",
                    Filter = "Shaders (*.json; *.glsl; *.frag; *.txt)|*.json;*.glsl;*.frag;*.txt|All files (*.*)|*.*",
                })
                {
                    if (d.ShowDialog(panel.FindForm()) != DialogResult.OK) return;
                    try
                    {
                        Choose(Library.Add(Shader.FromFile(d.FileName)));
                    }
                    catch (Exception x)
                    {
                        MessageBox.Show(panel.FindForm(), "The file could not be read as a shader.\n\n" + x.Message, "Import shader",
                                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            };
            remove.Click += (o, e) =>
            {
                var s = Chosen();
                if (s == null || s.BuiltIn) return;
                if (MessageBox.Show(panel.FindForm(), "Remove \"" + s.Name + "\" from the list? The shader's file is deleted.", "Remove shader",
                                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                try
                {
                    Library.Remove(s.Id);
                }
                catch (Exception x)
                {
                    MessageBox.Show(panel.FindForm(), x.Message, "Remove shader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                Choose(Builtin.All[0].Id);
            };
            folder.Click += (o, e) =>
            {
                try
                {
                    Directory.CreateDirectory(Library.MediaFolder);
                    Process.Start("explorer.exe", "\"" + Library.Folder + "\"");
                }
                catch (Exception x)
                {
                    MessageBox.Show(panel.FindForm(), x.Message, "Shader folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            // the preview says when a shader would not run
            var timer = new Timer { Interval = 700 };
            timer.Tick += (o, e) =>
            {
                var s = Chosen();
                if (s == null) return;
                ShaderScene.Status.TryGetValue(s.Id, out string now);
                if (now != shownStatus) Describe();
            };
            timer.Start();
            panel.Disposed += (o, e) => timer.Dispose();

            return (panel, Fill);
        }

        // ---------------------------------------------------------------- dialogs

        static Form Dialog(string text)
        {
            return new Form
            {
                Text = text, Font = SystemFonts.MessageBoxFont, AutoScaleMode = AutoScaleMode.None,
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false,
                StartPosition = FormStartPosition.CenterParent, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = S(12, 12, 12, 12),
            };
        }

        static FlowLayoutPanel Buttons(Form f, string ok, out Button okButton)
        {
            var row = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = S(0, 10, 0, 0) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(S(90), S(28)) };
            okButton = new Button { Text = ok, AutoSize = true, MinimumSize = new Size(S(90), S(28)) };
            row.Controls.Add(cancel);
            row.Controls.Add(okButton);
            f.AcceptButton = okButton;
            f.CancelButton = cancel;
            return row;
        }

        /// <summary>Asks for a link and a key and fetches the shader. Its id in the library, or null.</summary>
        static string FetchDialog(IWin32Window owner)
        {
            using (var f = Dialog("Fetch from Shadertoy"))
            {
                int w = S(420);
                var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
                Label L(string text, bool grey = false) => new Label
                {
                    Text = text, AutoSize = true, MaximumSize = new Size(w, 0), Margin = S(0, 6, 0, 2),
                    ForeColor = grey ? SystemColors.GrayText : SystemColors.ControlText,
                };
                var url = new TextBox { Width = w, Margin = S(0, 0, 0, 4) };
                try
                {
                    string clip = Clipboard.ContainsText() ? Clipboard.GetText() : "";
                    if (Online.IdOf(clip) != null && clip.Length < 200) url.Text = clip.Trim();
                }
                catch { }
                var key = new TextBox { Width = w, UseSystemPasswordChar = true, Text = Online.Key, Margin = S(0, 0, 0, 2) };
                var get = new LinkLabel { Text = "Get a key at shadertoy.com/myapps", AutoSize = true, Margin = S(0, 0, 0, 6) };
                get.LinkClicked += (o, e) =>
                {
                    try { Process.Start("https://www.shadertoy.com/myapps"); } catch { }
                };
                var status = L("", false);
                t.Controls.Add(L("Link to the shader, such as https://www.shadertoy.com/view/XsXXDn"));
                t.Controls.Add(url);
                t.Controls.Add(L("Your API key from Shadertoy (kept encrypted for your Windows user)"));
                t.Controls.Add(key);
                t.Controls.Add(get);
                t.Controls.Add(L("Shadertoy only hands out shaders their author has set to \"Public + API\". "
                    + "For others: open the shader on Shadertoy, copy the code in its tabs and use Paste code.", grey: true));
                t.Controls.Add(status);
                t.Controls.Add(Buttons(f, "Fetch", out Button ok));
                f.Controls.Add(t);

                string added = null;
                ok.Click += async (o, e) =>
                {
                    ok.Enabled = url.Enabled = key.Enabled = false;
                    status.ForeColor = SystemColors.ControlText;
                    status.Text = "Fetching …";
                    string link = url.Text, k = key.Text;
                    try
                    {
                        var (s, missing) = await Task.Run(() =>
                        {
                            var sh = Online.Fetch(link, k);
                            return (sh, Online.FetchMedia(sh));
                        });
                        Online.Key = k;
                        added = Library.Add(s);
                        if (missing.Count > 0)
                        {
                            MessageBox.Show(f, "\"" + s.Name + "\" is fetched, but " + (missing.Count == 1 ? "a texture" : missing.Count + " textures")
                                + " could not be, so it reads noise instead:\n\n" + string.Join("\n", missing.Select(Path.GetFileName))
                                + "\n\nPut the files in the media folder in the shader folder if you have them.", "Fetch from Shadertoy",
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        f.DialogResult = DialogResult.OK;
                    }
                    catch (Exception x)
                    {
                        if (f.IsDisposed) return;
                        status.ForeColor = Color.Firebrick;
                        status.Text = x.Message;
                        ok.Enabled = url.Enabled = key.Enabled = true;
                    }
                };
                return f.ShowDialog(owner) == DialogResult.OK ? added : null;
            }
        }

        /// <summary>Takes code pasted from Shadertoy's tabs. Its id in the library, or null.</summary>
        static string PasteDialog(IWin32Window owner)
        {
            using (var f = Dialog("Paste code"))
            {
                int w = S(640);
                var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
                Label L(string text, bool grey = false) => new Label
                {
                    Text = text, AutoSize = true, MaximumSize = new Size(w, 0), Margin = S(0, 6, 0, 2),
                    ForeColor = grey ? SystemColors.GrayText : SystemColors.ControlText,
                };
                var name = new TextBox { Width = S(320), Margin = S(0, 0, 0, 6) };
                var tabs = new TabControl { Size = new Size(w, S(340)) };
                var code = new Dictionary<string, TextBox>();
                Font mono;
                try { mono = new Font("Consolas", 9.5f); } catch { mono = new Font(FontFamily.GenericMonospace, 9.5f); }
                foreach (string tab in new[] { "Image", "Common", "Buffer A", "Buffer B", "Buffer C", "Buffer D" })
                {
                    var page = new TabPage(tab);
                    var box = new TextBox
                    {
                        Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, AcceptsTab = true, AcceptsReturn = true,
                        Dock = DockStyle.Fill, Font = mono, MaxLength = 0,
                    };
                    page.Controls.Add(box);
                    tabs.TabPages.Add(page);
                    code[tab] = box;
                }
                var status = L("");
                t.Controls.Add(L("Name"));
                t.Controls.Add(name);
                t.Controls.Add(L("Paste the code from the shader's tabs on Shadertoy. Image is needed; the others only if the shader has them. "
                    + "The buffers are wired to iChannel0, 1, 2 and 3 in the order A to D, in every step; channels with no buffer read noise. "
                    + "If the shader on Shadertoy wires its channels differently, change the iChannel numbers in the code.", grey: true));
                t.Controls.Add(tabs);
                t.Controls.Add(status);
                t.Controls.Add(Buttons(f, "Add", out Button ok));
                f.Controls.Add(t);

                string added = null;
                ok.Click += (o, e) =>
                {
                    Shader s;
                    try
                    {
                        s = Shader.FromCode(name.Text, code["Image"].Text, code["Common"].Text,
                                            new[] { code["Buffer A"].Text, code["Buffer B"].Text, code["Buffer C"].Text, code["Buffer D"].Text });
                    }
                    catch (Exception x)
                    {
                        status.ForeColor = Color.Firebrick;
                        status.Text = x.Message;
                        return;
                    }
                    // try it on the graphics card first, so that a mistake shows here and not as an empty screen
                    string error = Check(s);
                    if (error != null)
                    {
                        status.ForeColor = Color.Firebrick;
                        status.Text = "The shader could not be run:\n" + error;
                        return;
                    }
                    try
                    {
                        added = Library.Add(s);
                        f.DialogResult = DialogResult.OK;
                    }
                    catch (Exception x)
                    {
                        status.ForeColor = Color.Firebrick;
                        status.Text = x.Message;
                    }
                };
                f.Shown += (o, e) => name.Focus();
                return f.ShowDialog(owner) == DialogResult.OK ? added : null;
            }
        }

        /// <summary>Builds the shader once, small, on a graphics context of its own. Why it would not run, or null
        /// (also when there is no graphics card to try it on; then the preview tells).</summary>
        static string Check(Shader s)
        {
            Gpu gpu = null;
            try
            {
                gpu = Gpu.Get(out string why);
                if (gpu == null) return null;
                using (Runner.Build(gpu, s, 64, 64)) return null;
            }
            catch (Exception e)
            {
                return e.Message;
            }
            finally
            {
                gpu?.Dispose();
            }
        }
    }
}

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
                Shader.BuiltIn ? Shader.Name + "  (följer med)"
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
            var fetch = Btn("Hämta från Shadertoy …");
            var paste = Btn("Klistra in kod …");
            var import = Btn("Importera fil …");
            var remove = Btn("Ta bort");
            var folder = Btn("Öppna mappen");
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
                // the built-ins say "följer med skärmsläckaren" as their origin; those by others say where they are from
                bool borrowed = s.BuiltIn && s.Origin.StartsWith("shadertoy.com", StringComparison.OrdinalIgnoreCase);
                string from = s.BuiltIn && !borrowed ? "Följer med skärmsläckaren." : s.Origin.Length > 0 ? "Från " + s.Origin + "." : "";
                if (s.Author.Length > 0 && (!s.BuiltIn || borrowed)) from = "Av " + s.Author + (s.Origin.Length > 0 ? ", från " + s.Origin : "") + ".";
                if (borrowed) from = from.TrimEnd('.') + ". Följer med skärmsläckaren.";
                if (from.Length > 0) lines.Add(from);
                if (s.Description.Length > 0)
                {
                    string d = s.Description.Replace("\r", " ").Replace("\n", " ").Trim();
                    lines.Add(d.Length > 220 ? d.Substring(0, 217) + " …" : d);
                }
                int buffers = s.Buffers.Count();
                if (buffers > 0) lines.Add(buffers == 1 ? "Ritas i två steg (en buffer och bilden)." : "Ritas i " + (buffers + 1) + " steg (" + buffers + " buffrar och bilden).");
                var missing = Library.MissingMedia(s);
                if (missing.Count > 0)
                {
                    lines.Add("Saknar " + (missing.Count == 1 ? "en textur" : missing.Count + " texturer") + " (brus visas i stället): "
                        + string.Join(", ", missing.Select(Path.GetFileName)) + ". Lägg filerna i mappen media under shadermappen.");
                }
                var odd = s.Unsupported.ToList();
                if (odd.Count > 0) lines.Add("Läser " + string.Join(", ", odd) + ", som inte finns här; de kanalerna är svarta.");
                ShaderScene.Status.TryGetValue(s.Id, out shownStatus);
                if (shownStatus != null) lines.Add("Gick inte att köra senast:\n" + shownStatus);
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
                    Title = "Importera shader",
                    Filter = "Shaders (*.json; *.glsl; *.frag; *.txt)|*.json;*.glsl;*.frag;*.txt|Alla filer (*.*)|*.*",
                })
                {
                    if (d.ShowDialog(panel.FindForm()) != DialogResult.OK) return;
                    try
                    {
                        Choose(Library.Add(Shader.FromFile(d.FileName)));
                    }
                    catch (Exception x)
                    {
                        MessageBox.Show(panel.FindForm(), "Filen gick inte att läsa som en shader.\n\n" + x.Message, "Importera shader",
                                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            };
            remove.Click += (o, e) =>
            {
                var s = Chosen();
                if (s == null || s.BuiltIn) return;
                if (MessageBox.Show(panel.FindForm(), "Ta bort \"" + s.Name + "\" ur listan? Filen med shadern raderas.", "Ta bort shader",
                                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                try
                {
                    Library.Remove(s.Id);
                }
                catch (Exception x)
                {
                    MessageBox.Show(panel.FindForm(), x.Message, "Ta bort shader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                    MessageBox.Show(panel.FindForm(), x.Message, "Shadermappen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            var cancel = new Button { Text = "Avbryt", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(S(90), S(28)) };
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
            using (var f = Dialog("Hämta från Shadertoy"))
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
                var get = new LinkLabel { Text = "Skaffa en nyckel på shadertoy.com/myapps", AutoSize = true, Margin = S(0, 0, 0, 6) };
                get.LinkClicked += (o, e) =>
                {
                    try { Process.Start("https://www.shadertoy.com/myapps"); } catch { }
                };
                var status = L("", false);
                t.Controls.Add(L("Länk till shadern, som https://www.shadertoy.com/view/XsXXDn"));
                t.Controls.Add(url);
                t.Controls.Add(L("Din API-nyckel från Shadertoy (sparas krypterad för din Windows-användare)"));
                t.Controls.Add(key);
                t.Controls.Add(get);
                t.Controls.Add(L("Shadertoy lämnar bara ut shaders som skaparen har satt till \"Public + API\". "
                    + "För andra: öppna shadern på Shadertoy, kopiera koden i flikarna och använd Klistra in kod.", grey: true));
                t.Controls.Add(status);
                t.Controls.Add(Buttons(f, "Hämta", out Button ok));
                f.Controls.Add(t);

                string added = null;
                ok.Click += async (o, e) =>
                {
                    ok.Enabled = url.Enabled = key.Enabled = false;
                    status.ForeColor = SystemColors.ControlText;
                    status.Text = "Hämtar …";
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
                            MessageBox.Show(f, "\"" + s.Name + "\" är hämtad, men " + (missing.Count == 1 ? "en textur" : missing.Count + " texturer")
                                + " gick inte att hämta, så den läser brus i stället:\n\n" + string.Join("\n", missing.Select(Path.GetFileName))
                                + "\n\nLägg filerna i mappen media under shadermappen om du har dem.", "Hämta från Shadertoy",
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
            using (var f = Dialog("Klistra in kod"))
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
                t.Controls.Add(L("Namn"));
                t.Controls.Add(name);
                t.Controls.Add(L("Klistra in koden från shaderns flikar på Shadertoy. Image behövs; de andra bara om shadern har dem. "
                    + "Buffrarna kopplas till iChannel0, 1, 2 och 3 i ordningen A till D, i alla steg; kanaler utan buffer läser brus. "
                    + "Om shadern på Shadertoy kopplar kanalerna annorlunda, ändra iChannel-numren i koden.", grey: true));
                t.Controls.Add(tabs);
                t.Controls.Add(status);
                t.Controls.Add(Buttons(f, "Lägg till", out Button ok));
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
                        status.Text = "Shadern gick inte att köra:\n" + error;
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

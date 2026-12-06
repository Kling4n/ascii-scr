// Shadertoy: any shader from shadertoy.com, or one of those that come along, run on the
// graphics card and drawn in characters, through the picture tube like the rest.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AsciiSS.Shadertoy
{
    public sealed class ShadertoyAnimation : Animation
    {
        public override string Id => "shadertoy";
        public override string Name => "Shadertoy";
        public override string Description =>
            "Shaders från shadertoy.com, eller några som följer med, ritade i tecken. Shadern körs på grafikkortet, "
            + "och varje ruta får det tecken vars form bäst liknar bilden där.";

        static readonly Option[] options =
        {
            new CustomOption
            {
                Key = "shader", Label = "Shader", Value = "former", Make = ShaderPicker.Make,
                Help = "Vilken shader som visas. Lägg till fler från Shadertoy med knapparna under listan.",
            },
            new Toggle
            {
                Key = "rotate", Label = "Visa alla i tur och ordning", Value = false,
                Help = "Byter till nästa shader i listan efter en stund, i stället för att visa samma hela tiden.",
            },
            new Slider
            {
                Key = "minutes", Label = "Byt efter", Min = 1, Max = 30, Step = 1, Value = 3,
                Show = v => Math.Round(v) + " min", EnabledWhen = v => v.Bool("rotate"),
            },
            new Slider
            {
                Key = "speed", Label = "Hastighet", Min = 0.25f, Max = 2, Value = 1,
                Show = v => v.ToString("0.##", CultureInfo.CurrentCulture) + " ×",
                Help = "Hur fort tiden går i shadern.",
            },
            new Choice
            {
                Key = "glyphs", Label = "Välj efter", Value = "shape", Group = "Tecken",
                Items = new[] { ("shape", "Form och ljus"), ("ramp", "Bara ljus") },
                Help = "Form och ljus: där bilden har en kant eller en linje blir det tecknet som har samma form, som / \\ | _ ( ). "
                    + "Bara ljus: tecknen går från glesa till täta efter hur ljust det är, som . : + # @.",
            },
            new Choice
            {
                Key = "charset", Label = "Urval", Value = "mixed",
                Items = new[] { ("mixed", "Tecken och några bokstäver"), ("symbols", "Bara tecken"), ("all", "Alla, även siffror och bokstäver") },
            },
            new Slider
            {
                Key = "contrast", Label = "Kontrast", Min = 0.5f, Max = 2.5f, Value = 1.2f,
                Show = v => v.ToString("0.0", CultureInfo.CurrentCulture),
                Help = "Högre gör det mörka mörkare och det ljusa ljusare innan tecknen väljs, så att formerna framträder mer.",
            },
            new Slider
            {
                Key = "colour", Label = "Färgstyrka", Min = 0.5f, Max = 3, Value = 1.6f,
                Show = v => v.ToString("0.0", CultureInfo.CurrentCulture),
                Help = "Hur starkt tecknen lyser i bildens färger. Tecknen täcker bara en del av rutan, så de behöver lysa starkare än bilden.",
            },
            new Slider
            {
                Key = "backlight", Label = "Bakgrund", Value = 0.25f, Low = "bara tecken", High = "hela bilden",
                Help = "Hur mycket av bilden som lyser mellan tecknen. Längst till vänster syns bara tecknen.",
            },
        };

        public override IReadOnlyList<Option> Options => options;
        public override int MinCols => 128;
        public override int MinRows => 72;
        public override Backdrop Backdrop { get; } = new Backdrop { Vignette = 0.12f };

        public override IScene Create(int cols, int rows, float cellAspect, ulong seed, Values options) =>
            new ShaderScene(cols, rows, cellAspect);
    }

    /// <summary>A shader on one screen: run, read back and turned into characters each frame.</summary>
    sealed class ShaderScene : IScene, IDisposable
    {
        /// <summary>How each shader fared the last time a scene ran it: null if it ran, otherwise why not. For the panel.</summary>
        public static readonly ConcurrentDictionary<string, string> Status = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        const int Sx = 4;
        readonly int sy;
        public int Cols { get; }
        public int Rows { get; }
        public byte[] Cells { get; }
        public byte[] Light { get; }
        public float Time { get; private set; }
        public int CharCount { get; private set; }

        readonly byte[] prev;
        readonly Converter converter = new Converter();
        string charset = "mixed";
        string wanted, chosenBefore, showing;
        string overrideId;
        bool rotate;
        float minutes = 3, speed = 1, shaderTime, step, shownFor;

        Gpu gpu;
        bool gpuTried;
        string gpuError;
        Runner runner;
        string failure;
        int libraryWas = -1;

        public ShaderScene(int cols, int rows, float cellAspect)
        {
            Cols = cols;
            Rows = rows;
            // samples about as tall as they are wide, so that the shader is not stretched
            sy = Math.Max((int)Math.Round(Sx * cellAspect), 4);
            Cells = new byte[cols * rows * 4];
            Light = new byte[cols * rows * 4];
            prev = new byte[cols * rows];
        }

        public void Apply(Values o, bool thumbnail)
        {
            wanted = o.Text("shader");
            if (wanted != chosenBefore)
            {
                chosenBefore = wanted;
                overrideId = null;
                shownFor = 0;
            }
            rotate = o.Bool("rotate");
            minutes = o.Float("minutes");
            speed = o.Float("speed");
            converter.Shapes = o.Text("glyphs") != "ramp";
            charset = o.Text("charset");
            converter.Contrast = o.Float("contrast");
            converter.Colour = o.Float("colour");
            converter.Backlight = o.Float("backlight");
        }

        public void Advance(float dt)
        {
            Time += dt;
            step = dt * speed;
            shaderTime += step;
            shownFor += dt;
            if (rotate && shownFor > minutes * 60)
            {
                shownFor = 0;
                var all = Library.All();
                if (all.Count > 1)
                {
                    int i = all.FindIndex(s => string.Equals(s.Id, showing, StringComparison.OrdinalIgnoreCase));
                    overrideId = all[(i + 1) % all.Count].Id;
                }
            }
        }

        public void Render()
        {
            string id = overrideId ?? wanted ?? Builtin.All[0].Id;
            if (!gpuTried)
            {
                gpuTried = true;
                gpu = Gpu.Get(out gpuError);
                if (gpu == null) Log.Write("shadertoy: " + gpuError);
            }
            if (gpu == null)
            {
                Message("Shadertoy behöver ett grafikkort med OpenGL 3.3.", gpuError);
                return;
            }
            int changes = Library.Changes;
            if (id != showing || changes != libraryWas)
            {
                libraryWas = changes;
                runner?.Dispose();
                runner = null;
                failure = null;
                showing = id;
                shaderTime = 0;
                Array.Clear(prev, 0, prev.Length);
                var s = Library.Find(id) ?? Builtin.All[0];
                try
                {
                    runner = Runner.Build(gpu, s, Cols * Sx, Rows * sy);
                    Status[id] = null;
                }
                catch (Exception e)
                {
                    failure = "\"" + s.Name + "\" gick inte att köra.\n\n" + e.Message;
                    Status[id] = e.Message;
                    Log.Write("shadertoy " + id + ": " + e.Message.Replace("\n", " / "));
                }
            }
            if (runner == null)
            {
                Message(failure ?? "Shadern gick inte att köra.", null);
                return;
            }
            byte[] px = runner.Draw(shaderTime, step);
            var glyphs = Glyphs.For(Sx, sy, charset);
            CharCount = converter.Convert(px, runner.W, runner.H, glyphs, Cols, Rows, Cells, Light, prev);
        }

        /// <summary>Words on the screen instead of the shader, for when it cannot run.</summary>
        void Message(string text, string detail)
        {
            Array.Clear(Cells, 0, Cells.Length);
            Array.Clear(Light, 0, Light.Length);
            var lines = new List<string>();
            foreach (string para in (text + (detail != null ? "\n\n" + detail : "")).Split('\n'))
            {
                string rest = para;
                int width = Math.Max(Cols - 8, 20);
                do
                {
                    int cut = rest.Length <= width ? rest.Length : Math.Max(rest.LastIndexOf(' ', width), width / 2);
                    lines.Add(rest.Substring(0, cut));
                    rest = rest.Substring(cut).TrimStart();
                } while (rest.Length > 0);
            }
            int top = Math.Max((Rows - lines.Count) / 2, 1);
            int count = 0;
            for (int r = 0; r < lines.Count && top + r < Rows; r++)
            {
                string line = lines[r];
                for (int c = 0; c < line.Length && 4 + c < Cols; c++)
                {
                    char ch = Plain(line[c]);
                    if (ch <= 32 || ch >= 127) continue;
                    int o = ((top + r) * Cols + 4 + c) * 4;
                    Cells[o] = 255;
                    Cells[o + 1] = 190;
                    Cells[o + 2] = 90;
                    Cells[o + 3] = (byte)(ch - 32);
                    count++;
                }
            }
            CharCount = count;
        }

        /// <summary>The grid has only ASCII: å, ä and ö as a and o, and so on.</summary>
        static char Plain(char c)
        {
            if (c < 127) return c;
            string d = c.ToString().Normalize(NormalizationForm.FormD);
            return d.Length > 0 && d[0] < 127 ? d[0] : c == '×' ? 'x' : c == '–' || c == '—' ? '-' : c == '…' ? '.' : '?';
        }

        public string Text()
        {
            var sb = new StringBuilder(Rows * (Cols + 1));
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    byte g = Cells[(r * Cols + c) * 4 + 3];
                    sb.Append(g > 0 ? (char)(g + 32) : ' ');
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        public void Dispose()
        {
            try
            {
                runner?.Dispose();
                runner = null;
                gpu?.Dispose();
                gpu = null;
            }
            catch (Exception e)
            {
                Log.Write("shadertoy: " + e.Message);
            }
        }
    }
}

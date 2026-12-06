// The reef: a fish, a crab and an anemone on the sea floor, from ASCII Reef by a0s (MIT),
// with its music.
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AsciiSS.Reef
{
    public sealed class ReefAnimation : Animation
    {
        public override string Id => "reef";
        public override string Name => "Revet";
        public override string Description =>
            "Ett korallrev på havsbotten med en fisk, en krabba som gräver i sanden och en anemon som vajar. "
            + "Från ASCII Reef av a0s.";

        static readonly Option[] options =
        {
            new Toggle { Key = "fish", Label = "Fisk", Value = true },
            new Toggle { Key = "crab", Label = "Krabba", Value = true },
            new Choice
            {
                Key = "legs", Label = "Krabbans ben", Value = "outline",
                Items = new[] { ("outline", "Kontur och fyllning"), ("strokes", "Streck") },
                Help = "Hur krabbans ben ritas: med kontur och fyllning som klorna, eller som enkla streck.",
                EnabledWhen = v => v.Bool("crab"),
            },
            new Slider
            {
                Key = "lowest", Label = "Fiskens lägsta nivå", Value = 0, Low = "ända ner", High = "bara uppe",
                Help = "Hur långt ner fisken simmar, räknat från dess högsta nivå: längst till vänster simmar den "
                    + "ända ner till sanden, längst till höger håller den sig högst upp.",
                EnabledWhen = v => v.Bool("fish"),
            },
            new Toggle
            {
                Key = "hud", Label = "Statusrad", Value = true,
                Help = "Raden med siffror uppe till vänster, som \"tail 1.3 Hz  speed 0.46  chars 3995\".",
            },
            new Toggle
            {
                Key = "music", Label = "Musik", Value = true, Group = "Ljud",
                Help = "Lugn musik i skärmsläckaren. Den spelas inte i förhandsvisningen.",
            },
            new Slider { Key = "volume", Label = "Volym", Value = 0.6f, EnabledWhen = v => v.Bool("music") },
        };

        public override IReadOnlyList<Option> Options => options;
        public override int MinCols => 110;
        public override int MinRows => 60;

        // deep water, a little lighter where the light comes in, and a halo added on top
        public override Backdrop Backdrop { get; } = new Backdrop
        {
            Top = new Rgb(0.016f, 0.026f, 0.050f),
            Bottom = new Rgb(0.004f, 0.006f, 0.012f),
            Vignette = 0.55f, CenterX = 0.5f, CenterY = 0.42f,
            SquareLight = false, LightGain = 0.34f, LightVignetted = false,
        };

        public override IScene Create(int cols, int rows, float cellAspect, ulong seed, Values options) =>
            new Adapter(new ReefScene(cols, rows, cellAspect, seed));

        readonly object gate = new object();
        int showing;

        public override void Started(Values options)
        {
            lock (gate)
            {
                if (++showing == 1 && options.Bool("music")) Platform.Music?.Start(options.Float("volume"));
            }
        }

        public override void Stopped()
        {
            lock (gate)
            {
                // the fade takes a moment, which the screen drawing should not wait for
                if (--showing == 0 && Platform.Music != null) Task.Run(() => Platform.Music.Stop(0.8f));
            }
        }

        public override void Leaving() => Platform.Music?.Stop(0.25f);

        sealed class Adapter : IScene
        {
            readonly ReefScene scene;
            public Adapter(ReefScene scene) { this.scene = scene; }
            public int Cols => scene.cols;
            public int Rows => scene.rows;
            public byte[] Cells => scene.cells;
            public byte[] Light => scene.glow;
            public float Time => scene.time;
            public int CharCount => scene.charCount;

            public void Apply(Values o, bool thumbnail)
            {
                scene.showHUD = o.Bool("hud") && !thumbnail;
                scene.lowest = o.Float("lowest");
                scene.showFish = o.Bool("fish");
                scene.showCrab = o.Bool("crab");
                scene.crab.outlinedLegs = o.Text("legs") == "outline";
            }

            public void Advance(float dt) => scene.advance(dt);
            public void Render() => scene.render();
            public string Text() => scene.text();
        }
    }
}

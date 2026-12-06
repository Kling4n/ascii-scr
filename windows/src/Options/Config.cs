// All the settings at once: the general ones, the picture tube and each animation's own.
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace AsciiSS
{
    public sealed class Config
    {
        public const string Random = "random", Cycle = "cycle";

        public static readonly Section GeneralSection = new Section("general", "Allmänt", new Option[]
        {
            new Choice
            {
                Key = "animation", Label = "Animation", Value = Animation.All[0].Id,
                Items = Animation.All.Select(a => (a.Id, a.Name))
                    .Concat(new[] { (Random, "Slumpa en på varje skärm"), (Cycle, "Växla mellan alla") }).ToArray(),
                Help = "Vad skärmsläckaren visar. Med flera skärmar får varje skärm sin egen himmel, sitt eget rev och så vidare.",
            },
            new Slider
            {
                Key = "minutes", Label = "Byt efter", Min = 1, Max = 30, Step = 1, Value = 5,
                Show = v => Math.Round(v) + " min", EnabledWhen = v => v.Text("animation") == Cycle,
                Help = "Hur länge varje animation visas innan nästa tar vid.",
            },
        });

        public Values General, Tube;
        public readonly Dictionary<string, Values> Anims = new Dictionary<string, Values>(StringComparer.OrdinalIgnoreCase);

        public Values Of(Animation a) => Anims[a.Id];

        /// <summary>Every section, the general one first, then the picture tube, then the animations.</summary>
        public IEnumerable<Values> All => new[] { General, Tube }.Concat(Animation.All.Select(Of));

        public Values Find(string sectionId) => All.FirstOrDefault(v => string.Equals(v.Section.Id, sectionId, StringComparison.OrdinalIgnoreCase));

        TubeLook look;
        /// <summary>The picture tube as numbers. Worked out once: a running view gets a config no one changes.</summary>
        public TubeLook Look => look ?? (look = TubeLook.From(Tube));

        public static Config Defaults()
        {
            var c = new Config { General = GeneralSection.Defaults(), Tube = AsciiSS.Tube.Section.Defaults() };
            foreach (var a in Animation.All) c.Anims[a.Id] = a.Section.Defaults();
            return c;
        }

        public static Config Load()
        {
            if (!Section.Saved()) return FromOldPrograms();
            var c = new Config { General = GeneralSection.Load(), Tube = AsciiSS.Tube.Section.Load() };
            foreach (var a in Animation.All) c.Anims[a.Id] = a.Section.Load();
            return c;
        }

        public void Save()
        {
            foreach (var v in All) v.Section.Save(v);
        }

        public Config Clone()
        {
            var c = new Config { General = General.Clone(), Tube = Tube.Clone() };
            foreach (var kv in Anims) c.Anims[kv.Key] = kv.Value.Clone();
            return c;
        }

        /// <summary>The settings of the separate Norrsken and ASCII Reef screen savers, where there
        /// are some and nothing of this one's yet.</summary>
        static Config FromOldPrograms()
        {
            var c = Defaults();
            try
            {
                void From(string keyPath, Values into, params (string from, string to)[] names)
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(keyPath))
                    {
                        if (key == null) return;
                        foreach (var (from, to) in names)
                        {
                            if (!(key.GetValue(from) is int v)) continue;
                            switch (into.Section.Find(to))
                            {
                                case Toggle _: into.Set(to, v != 0); break;
                                case Slider _: into.Set(to, v / 100f); break;
                                case Choice _ when to == "legs": into.Set(to, v != 0 ? "outline" : "strokes"); break;
                                case Choice _ when to == "rasterization": into.Set(to, v != 0 ? "scanlines" : "none"); break;
                            }
                        }
                    }
                }
                From(@"Software\Norrsken", c.Tube, ("bloom", "bloom"), ("afterglow", "burnIn"), ("scanlines", "rasterization"));
                From(@"Software\AsciiReef", c.Anims["reef"], ("music", "music"), ("volume", "volume"), ("hud", "hud"),
                     ("lowest", "lowest"), ("fish", "fish"), ("crab", "crab"), ("outline", "legs"));
            }
            catch (Exception e)
            {
                Log.Write("old settings: " + e.Message);
            }
            return c;
        }
    }
}

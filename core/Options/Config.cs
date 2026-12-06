// All the settings at once: the general ones, the picture tube and each animation's own.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AsciiSS
{
    public sealed class Config
    {
        public const string Random = "random", Cycle = "cycle";

        public static readonly Section GeneralSection = new Section("general", "General", new Option[]
        {
            new Choice
            {
                Key = "animation", Label = "Animation", Value = Animation.All[0].Id,
                Items = Animation.All.Select(a => (a.Id, a.Name))
                    .Concat(new[] { (Random, "A random one on each screen"), (Cycle, "Take turns, all of them") }).ToArray(),
                Help = "What the screen saver shows. With several screens, each screen gets its own sky, its own reef and so on.",
            },
            new Slider
            {
                Key = "minutes", Label = "Switch after", Min = 1, Max = 30, Step = 1, Value = 5,
                Show = v => Math.Round(v) + " min", EnabledWhen = v => v.Text("animation") == Cycle,
                Help = "How long each animation is shown before the next one takes over.",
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

        /// <summary>The defaults, with whatever the platform brings over from the programs this one
        /// replaced (the separate Norrsken and ASCII Reef screen savers on Windows).</summary>
        static Config FromOldPrograms()
        {
            var c = Defaults();
            try
            {
                Platform.ImportOld?.Invoke(c);
            }
            catch (Exception e)
            {
                Log.Write("old settings: " + e.Message);
            }
            return c;
        }
    }
}

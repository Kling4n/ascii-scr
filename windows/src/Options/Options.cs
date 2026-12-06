// Settings described as data, so that the settings panel can lay itself out from
// them: every animation, the picture tube and the general part each list their
// options, and the panel makes a slider, a check box, a list or a colour button
// for each one. Kept in HKEY_CURRENT_USER\Software\AsciiSS\<section>, as text.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Microsoft.Win32;

namespace AsciiSS
{
    /// <summary>One setting: what it is called, where it goes in the panel and what it is to begin with.</summary>
    public abstract class Option
    {
        /// <summary>The name it is stored under, and used on the command line.</summary>
        public string Key;
        public string Label;
        /// <summary>A sentence or two for the tooltip.</summary>
        public string Help;
        /// <summary>The page it goes on, for a section with more than one; null for the first.</summary>
        public string Page;
        /// <summary>A heading above it on its page.</summary>
        public string Group;
        /// <summary>Part of a picture-tube profile (as opposed to how fast or how well it is drawn).</summary>
        public bool InProfile = true;
        /// <summary>Whether it means anything with the other settings as they are; greyed out when not.</summary>
        public Func<Values, bool> EnabledWhen;

        public abstract object Default { get; }
        public abstract string Write(object value);
        /// <summary>The value written by <see cref="Write"/>, or null if it is not one.</summary>
        public abstract object Read(string text);

        protected static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    }

    /// <summary>A number between two ends, as a slider.</summary>
    public sealed class Slider : Option
    {
        public float Min = 0, Max = 1, Value;
        /// <summary>Steps along the slider; 0 for about a hundred.</summary>
        public float Step;
        /// <summary>What the ends stand for, under the slider; or null for the value beside it.</summary>
        public string Low, High;
        /// <summary>How the value is shown beside the slider; a percentage of the way along if null.</summary>
        public Func<float, string> Show;

        public override object Default => Value;
        public override string Write(object value) => ((float)value).ToString("0.###", Inv);

        public override object Read(string text) =>
            float.TryParse(text, NumberStyles.Float, Inv, out float v) && !float.IsNaN(v) ? (object)Clamp(v) : null;

        public float Clamp(float v) => Math.Min(Math.Max(v, Min), Max);

        public string Text(float v) => Show != null ? Show(v) : (int)Math.Round(100 * (v - Min) / (Max - Min)) + " %";
    }

    /// <summary>On or off, as a check box.</summary>
    public sealed class Toggle : Option
    {
        public bool Value;
        public override object Default => Value;
        public override string Write(object value) => (bool)value ? "1" : "0";
        public override object Read(string text) => text == "1" ? true : text == "0" ? (object)false : null;
    }

    /// <summary>One of a few, as a list.</summary>
    public sealed class Choice : Option
    {
        public (string Key, string Label)[] Items;
        public string Value;
        public override object Default => Value;
        public override string Write(object value) => (string)value;
        public override object Read(string text) => Items.Any(i => i.Key == text) ? text : null;
    }

    /// <summary>A colour, as a button that opens the colour dialog.</summary>
    public sealed class ColorOption : Option
    {
        public Color Value;
        public override object Default => Value;
        public override string Write(object value) => Hex((Color)value);

        public override object Read(string text)
        {
            if (text == null || text.Length != 7 || text[0] != '#') return null;
            return int.TryParse(text.Substring(1), NumberStyles.HexNumber, Inv, out int v)
                ? (object)Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255) : null;
        }

        public static string Hex(Color c) => "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
    }

    /// <summary>A typeface with letters of one width, as a list of the ones installed.</summary>
    public sealed class FontOption : Option
    {
        public string Value;
        public override object Default => Value;
        public override string Write(object value) => (string)value;
        public override object Read(string text) => string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>A text value that its animation shows in the panel with a control of its own,
    /// such as the list of shaders with buttons to add more.</summary>
    public sealed class CustomOption : Option
    {
        public string Value = "";
        /// <summary>Makes the control, given the panel's values and a call for when the control has
        /// changed one; returns it with a call that shows the values again after they changed elsewhere.</summary>
        public Func<Values, Action, (System.Windows.Forms.Control Control, Action Show)> Make;
        public override object Default => Value;
        public override string Write(object value) => (string)value;
        public override object Read(string text) => text;
    }

    /// <summary>Options that are kept together under one name.</summary>
    public sealed class Section
    {
        public readonly string Id;
        public readonly string Name;
        public readonly IReadOnlyList<Option> Options;
        readonly Dictionary<string, Option> byKey;

        public Section(string id, string name, IEnumerable<Option> options)
        {
            Id = id;
            Name = name;
            Options = options.ToList();
            byKey = Options.ToDictionary(o => o.Key, StringComparer.OrdinalIgnoreCase);
        }

        public Option Find(string key) => byKey.TryGetValue(key, out Option o) ? o : null;

        /// <summary>The pages of the section, in the order their first options come.</summary>
        public IEnumerable<string> Pages => Options.Select(o => o.Page).Distinct();

        public Values Defaults() => new Values(this);

        const string Root = @"Software\AsciiSS";

        public Values Load()
        {
            var v = Defaults();
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Root + "\\" + Id))
                {
                    if (key == null) return v;
                    foreach (var o in Options)
                    {
                        object x = key.GetValue(o.Key) is string s ? o.Read(s) : null;
                        if (x != null) v.Set(o.Key, x);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Write("settings " + Id + ": " + e.Message);
            }
            return v;
        }

        public static bool Saved()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Root)) return key != null;
            }
            catch
            {
                return false;
            }
        }

        public void Save(Values v)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(Root + "\\" + Id))
                {
                    foreach (var o in Options) key.SetValue(o.Key, o.Write(v.Get(o.Key)), RegistryValueKind.String);
                }
            }
            catch (Exception e)
            {
                Log.Write("settings " + Id + ": " + e.Message);
            }
        }
    }

    /// <summary>A value for every option of a section. The settings panel changes its own copy;
    /// a running view only ever gets one that no one changes any more.</summary>
    public sealed class Values
    {
        public readonly Section Section;
        readonly Dictionary<string, object> map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        public Values(Section section)
        {
            Section = section;
            foreach (var o in section.Options) map[o.Key] = o.Default;
        }

        public object Get(string key) => map.TryGetValue(key, out object v) ? v : throw new KeyNotFoundException(Section.Id + "." + key);

        public float Float(string key) => (float)Get(key);
        public bool Bool(string key) => (bool)Get(key);
        public string Text(string key) => (string)Get(key);
        public Color Color(string key) => (Color)Get(key);

        public void Set(string key, object value)
        {
            Option o = Section.Find(key) ?? throw new KeyNotFoundException(Section.Id + "." + key);
            if (o is Slider s && value is float f) value = s.Clamp(f);
            map[o.Key] = value;
        }

        /// <summary>Sets an option from text, as on the command line. False if there is no such
        /// option or the text is not a value of it.</summary>
        public bool TrySet(string key, string text)
        {
            Option o = Section.Find(key);
            object v = o?.Read(text);
            if (v == null) return false;
            Set(o.Key, v);
            return true;
        }

        public Values Clone()
        {
            var c = new Values(Section);
            foreach (var kv in map) c.map[kv.Key] = kv.Value;
            return c;
        }

        public bool SameAs(Values other) =>
            other != null && other.Section == Section && map.All(kv => Equals(kv.Value, other.map[kv.Key]));
    }
}

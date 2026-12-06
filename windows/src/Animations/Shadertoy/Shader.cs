// A shader in Shadertoy's form: passes of GLSL (Common, Buffer A to D, Image), each
// reading up to four inputs. Read from Shadertoy's JSON (its API, or the page's own
// data), from code pasted in the panel, or from a file; kept as JSON in the
// shader library under %LOCALAPPDATA%\AsciiSS\Shadertoy.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace AsciiSS.Shadertoy
{
    /// <summary>What one of a pass's four channels reads.</summary>
    public sealed class Input
    {
        public int Channel;
        /// <summary>texture, buffer, keyboard, cubemap, volume, music, webcam, video and so on, as Shadertoy names them.</summary>
        public string Type = "texture";
        /// <summary>For a texture, its path on Shadertoy (/media/a/....png); for a buffer, A to D.</summary>
        public string Source = "";
        public string Filter = "linear", Wrap = "clamp";
        public bool Flip = true;
    }

    public sealed class Pass
    {
        /// <summary>image, buffer or common; other kinds (sound, cubemap) are kept but not run.</summary>
        public string Kind = "image";
        /// <summary>A to D for a buffer.</summary>
        public string Target = "";
        public string Code = "";
        public readonly List<Input> Inputs = new List<Input>();
    }

    public sealed class Shader
    {
        public string Id, Name, Author = "", Description = "";
        /// <summary>Where it came from, in words for the panel.</summary>
        public string Origin = "";
        public bool BuiltIn;
        public readonly List<Pass> Passes = new List<Pass>();

        public string Common => string.Join("\n", Passes.Where(p => p.Kind == "common").Select(p => p.Code));
        public Pass Image => Passes.FirstOrDefault(p => p.Kind == "image");

        /// <summary>The buffers in the order Shadertoy draws them.</summary>
        public IEnumerable<Pass> Buffers => Passes.Where(p => p.Kind == "buffer").OrderBy(p => p.Target, StringComparer.Ordinal);

        /// <summary>Textures it reads from Shadertoy's media.</summary>
        public IEnumerable<string> Media =>
            Passes.SelectMany(p => p.Inputs).Where(i => i.Type == "texture" && i.Source.StartsWith("/media/")).Select(i => i.Source).Distinct();

        /// <summary>Inputs it reads that cannot be had here: sound, a camera, the keyboard and so on.</summary>
        public IEnumerable<string> Unsupported =>
            Passes.Where(p => p.Kind == "image" || p.Kind == "buffer").SelectMany(p => p.Inputs)
                  .Where(i => i.Type != "texture" && i.Type != "buffer").Select(i => i.Type).Distinct();

        public override string ToString() => Name;

        // ---------------------------------------------------------------- reading

        static JavaScriptSerializer Json() => new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 64 };

        static string Str(IDictionary<string, object> d, string key) =>
            d != null && d.TryGetValue(key, out object v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;

        static IDictionary<string, object> Obj(IDictionary<string, object> d, string key) =>
            d != null && d.TryGetValue(key, out object v) ? v as IDictionary<string, object> : null;

        static IEnumerable<IDictionary<string, object>> List(IDictionary<string, object> d, string key) =>
            d != null && d.TryGetValue(key, out object v) && v is IEnumerable e && !(v is string)
                ? e.OfType<IDictionary<string, object>>() : Enumerable.Empty<IDictionary<string, object>>();

        // the ids Shadertoy gives the buffers' outputs: in its API, and on its pages
        static readonly Dictionary<string, string> BufferIds = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["257"] = "A", ["258"] = "B", ["259"] = "C", ["260"] = "D",
            ["4dXGR8"] = "A", ["XsXGR8"] = "B", ["4sXGR8"] = "C", ["XdfGR8"] = "D",
        };

        /// <summary>A shader from Shadertoy's JSON: what its API returns, the data its pages load, or a file
        /// written by <see cref="ToJson"/>.</summary>
        public static Shader FromJson(string json)
        {
            object root;
            try
            {
                root = Json().DeserializeObject(json);
            }
            catch (Exception e)
            {
                throw new FormatException("Det är inte JSON som går att läsa: " + e.Message);
            }
            if (root is object[] arr && arr.Length > 0) root = arr[0];
            var top = root as IDictionary<string, object> ?? throw new FormatException("Det finns ingen shader i den JSON:en.");
            string error = Str(top, "Error");
            if (error != null) throw new FormatException("Shadertoy svarade: " + error);
            var s = Obj(top, "Shader") ?? top;
            var info = Obj(s, "info");
            if (!List(s, "renderpass").Any()) throw new FormatException("Det finns inga pass (renderpass) i den JSON:en.");

            var shader = new Shader
            {
                Id = Str(info, "id") ?? "",
                Name = Str(info, "name") ?? "Namnlös",
                Author = Str(info, "username") ?? "",
                Description = Str(info, "description") ?? "",
            };
            shader.Origin = Str(s, "origin") ?? (shader.Id.Length > 0 ? "shadertoy.com/view/" + shader.Id : "");

            // which buffer each output id belongs to, to follow the inputs that read them
            var owner = new Dictionary<string, string>(BufferIds, StringComparer.Ordinal);
            var passes = List(s, "renderpass").ToList();
            foreach (var rp in passes)
            {
                string name = Str(rp, "name") ?? "";
                if ((Str(rp, "type") ?? "") != "buffer" || name.Length == 0) continue;
                string letter = name.Substring(name.Length - 1).ToUpperInvariant();
                foreach (var o in List(rp, "outputs"))
                {
                    string id = Str(o, "id");
                    if (id != null) owner[id] = letter;
                }
            }

            foreach (var rp in passes)
            {
                string name = Str(rp, "name") ?? "";
                var pass = new Pass { Kind = Str(rp, "type") ?? "image", Code = (Str(rp, "code") ?? "").Replace("\r\n", "\n") };
                if (pass.Kind == "buffer") pass.Target = name.Length > 0 ? name.Substring(name.Length - 1).ToUpperInvariant() : "A";
                foreach (var i in List(rp, "inputs"))
                {
                    var input = new Input
                    {
                        Channel = int.TryParse(Str(i, "channel"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ch) ? ch : 0,
                        Type = Str(i, "ctype") ?? Str(i, "type") ?? "texture",
                        Source = Str(i, "src") ?? Str(i, "filepath") ?? "",
                    };
                    var sampler = Obj(i, "sampler");
                    if (sampler != null)
                    {
                        input.Filter = Str(sampler, "filter") ?? input.Filter;
                        input.Wrap = Str(sampler, "wrap") ?? input.Wrap;
                        string vflip = Str(sampler, "vflip");
                        if (vflip != null) input.Flip = vflip.Equals("true", StringComparison.OrdinalIgnoreCase);
                    }
                    if (input.Type == "buffer")
                    {
                        string id = Str(i, "id") ?? "";
                        if (owner.TryGetValue(id, out string letter)) input.Source = letter;
                        else
                        {
                            var m = Regex.Match(input.Source, @"buffer0(\d)");
                            input.Source = m.Success ? ((char)('A' + int.Parse(m.Groups[1].Value))).ToString() : "A";
                        }
                    }
                    if (input.Channel >= 0 && input.Channel < 4) pass.Inputs.Add(input);
                }
                shader.Passes.Add(pass);
            }
            if (shader.Image == null) throw new FormatException("Shadern har inget Image-pass.");
            return shader;
        }

        /// <summary>A shader from code pasted from Shadertoy's tabs. Each pass reads the buffers on
        /// iChannel0 to 3 in the order A to D, and a channel with no buffer reads noise.</summary>
        public static Shader FromCode(string name, string image, string common = null, string[] buffers = null)
        {
            if (string.IsNullOrWhiteSpace(image)) throw new FormatException("Image-fliken är tom.");
            var s = new Shader { Name = string.IsNullOrWhiteSpace(name) ? "Egen shader" : name.Trim(), Origin = "inklistrad kod" };
            var letters = new List<string>();
            if (buffers != null)
            {
                for (int k = 0; k < buffers.Length && k < 4; k++)
                {
                    if (!string.IsNullOrWhiteSpace(buffers[k])) letters.Add(((char)('A' + k)).ToString());
                }
            }
            void Wire(Pass p)
            {
                for (int c = 0; c < 4; c++)
                {
                    p.Inputs.Add(c < letters.Count
                        ? new Input { Channel = c, Type = "buffer", Source = letters[c], Filter = "linear", Wrap = "clamp" }
                        : new Input { Channel = c, Type = "texture", Source = "noise", Filter = "mipmap", Wrap = "repeat" });
                }
            }
            if (!string.IsNullOrWhiteSpace(common)) s.Passes.Add(new Pass { Kind = "common", Code = common.Replace("\r\n", "\n") });
            foreach (string l in letters)
            {
                var p = new Pass { Kind = "buffer", Target = l, Code = buffers[l[0] - 'A'].Replace("\r\n", "\n") };
                Wire(p);
                s.Passes.Add(p);
            }
            var img = new Pass { Kind = "image", Code = image.Replace("\r\n", "\n") };
            Wire(img);
            s.Passes.Add(img);
            return s;
        }

        /// <summary>A file: Shadertoy's JSON, or the code of an Image pass.</summary>
        public static Shader FromFile(string path)
        {
            string text = File.ReadAllText(path);
            string t = text.TrimStart();
            if (t.StartsWith("{") || t.StartsWith("["))
            {
                var s = FromJson(text);
                if (s.Origin.Length == 0) s.Origin = Path.GetFileName(path);
                return s;
            }
            var c = FromCode(Path.GetFileNameWithoutExtension(path), text);
            c.Origin = Path.GetFileName(path);
            return c;
        }

        // ---------------------------------------------------------------- writing

        /// <summary>The shader in Shadertoy's JSON, as its API gives it, which <see cref="FromJson"/> reads back.</summary>
        public string ToJson()
        {
            var passes = new List<object>();
            foreach (var p in Passes)
            {
                var inputs = p.Inputs.Select(i => (object)new Dictionary<string, object>
                {
                    ["id"] = i.Type == "buffer" ? (257 + (i.Source[0] - 'A')).ToString(CultureInfo.InvariantCulture) : "",
                    ["src"] = i.Type == "buffer" ? "/media/previz/buffer0" + (i.Source[0] - 'A') + ".png" : i.Source,
                    ["ctype"] = i.Type,
                    ["channel"] = i.Channel,
                    ["sampler"] = new Dictionary<string, object> { ["filter"] = i.Filter, ["wrap"] = i.Wrap, ["vflip"] = i.Flip ? "true" : "false" },
                }).ToList();
                var outputs = new List<object>();
                if (p.Kind == "buffer") outputs.Add(new Dictionary<string, object> { ["id"] = (257 + (p.Target[0] - 'A')).ToString(CultureInfo.InvariantCulture), ["channel"] = 0 });
                passes.Add(new Dictionary<string, object>
                {
                    ["inputs"] = inputs,
                    ["outputs"] = outputs,
                    ["code"] = p.Code,
                    ["name"] = p.Kind == "buffer" ? "Buffer " + p.Target : p.Kind == "common" ? "Common" : p.Kind == "image" ? "Image" : p.Kind,
                    ["type"] = p.Kind,
                });
            }
            var doc = new Dictionary<string, object>
            {
                ["Shader"] = new Dictionary<string, object>
                {
                    ["ver"] = "0.1",
                    ["origin"] = Origin,
                    ["info"] = new Dictionary<string, object> { ["id"] = Id, ["name"] = Name, ["username"] = Author, ["description"] = Description },
                    ["renderpass"] = passes,
                },
            };
            return Json().Serialize(doc);
        }
    }

    /// <summary>The shaders there are: the ones that come with the screen saver, and the ones added in the panel.</summary>
    public static class Library
    {
        public static string Folder => Path.Combine(Log.Folder, "Shadertoy");
        /// <summary>Textures from Shadertoy, by their file names there.</summary>
        public static string MediaFolder => Path.Combine(Folder, "media");

        public static IReadOnlyList<Shader> BuiltIns => Builtin.All;

        /// <summary>Counts every shader added or taken away, so that one fetched again under the same id is run anew.</summary>
        public static int Changes;

        /// <summary>The ones added in the panel, by name.</summary>
        public static List<Shader> Users()
        {
            var list = new List<Shader>();
            try
            {
                if (!Directory.Exists(Folder)) return list;
                foreach (string f in Directory.GetFiles(Folder, "*.json"))
                {
                    try
                    {
                        var s = Shader.FromJson(File.ReadAllText(f));
                        s.Id = Path.GetFileNameWithoutExtension(f);
                        list.Add(s);
                    }
                    catch (Exception e)
                    {
                        Log.Write("shader " + Path.GetFileName(f) + ": " + e.Message);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Write("shaders: " + e.Message);
            }
            return list.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static List<Shader> All() => BuiltIns.Concat(Users()).ToList();

        public static Shader Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            var b = BuiltIns.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
            if (b != null) return b;
            if (id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            string path = Path.Combine(Folder, id + ".json");
            try
            {
                if (!File.Exists(path)) return null;
                var s = Shader.FromJson(File.ReadAllText(path));
                s.Id = id;
                return s;
            }
            catch (Exception e)
            {
                Log.Write("shader " + id + ": " + e.Message);
                return null;
            }
        }

        /// <summary>Keeps it in the library under an id of its own, which it returns.</summary>
        public static string Add(Shader s)
        {
            Directory.CreateDirectory(Folder);
            string id = s.Id != null && Regex.IsMatch(s.Id, "^[A-Za-z0-9]{6}$") ? "st-" + s.Id : null;
            if (id == null)
            {
                // å, ä and ö as a and o, and so on, before anything else becomes a dash
                string plain = new string(s.Name.ToLowerInvariant().Normalize(NormalizationForm.FormD)
                    .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
                string slug = Regex.Replace(plain, "[^a-z0-9]+", "-").Trim('-');
                if (slug.Length == 0) slug = "shader";
                if (slug.Length > 32) slug = slug.Substring(0, 32);
                id = "egen-" + slug;
                for (int n = 2; File.Exists(Path.Combine(Folder, id + ".json")); n++) id = "egen-" + slug + "-" + n;
            }
            File.WriteAllText(Path.Combine(Folder, id + ".json"), s.ToJson(), new UTF8Encoding(false));
            s.Id = id;
            System.Threading.Interlocked.Increment(ref Changes);
            return id;
        }

        public static void Remove(string id)
        {
            if (BuiltIns.Any(s => s.Id == id)) return;
            string path = Path.Combine(Folder, id + ".json");
            if (File.Exists(path)) File.Delete(path);
            System.Threading.Interlocked.Increment(ref Changes);
        }

        /// <summary>The media path's file in the library, or null when it has not been fetched.</summary>
        public static string MediaFile(string src)
        {
            string name = Path.GetFileName(src ?? "");
            if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            string path = Path.Combine(MediaFolder, name);
            return File.Exists(path) ? path : null;
        }

        /// <summary>The media it reads that are not in the library.</summary>
        public static List<string> MissingMedia(Shader s) => s.Media.Where(m => MediaFile(m) == null).ToList();
    }

    /// <summary>Shadertoy over the network, the way its API is meant to be used: with a key of one's own.</summary>
    public static class Online
    {
        const string Agent = "AsciiSS/1.0 (screen saver; +shader import)";

        /// <summary>The shader's id in a link to it (shadertoy.com/view/XsXXDn), or the id itself.</summary>
        public static string IdOf(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            text = text.Trim();
            var m = Regex.Match(text, @"shadertoy\.com/(?:view|embed)/([A-Za-z0-9]{6})", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
            return Regex.IsMatch(text, "^[A-Za-z0-9]{6}$") ? text : null;
        }

        static string KeyFile => Path.Combine(Library.Folder, "api-key.bin");

        /// <summary>The API key, kept encrypted for this Windows user.</summary>
        public static string Key
        {
            get
            {
                try
                {
                    if (!File.Exists(KeyFile)) return "";
                    return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, DataProtectionScope.CurrentUser));
                }
                catch
                {
                    return "";
                }
            }
            set
            {
                Directory.CreateDirectory(Library.Folder);
                if (string.IsNullOrWhiteSpace(value))
                {
                    if (File.Exists(KeyFile)) File.Delete(KeyFile);
                    return;
                }
                File.WriteAllBytes(KeyFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(value.Trim()), null, DataProtectionScope.CurrentUser));
            }
        }

        static string Get(string url, out HttpStatusCode status)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = Agent;
            req.Timeout = 20000;
            req.ReadWriteTimeout = 20000;
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    status = resp.StatusCode;
                    return r.ReadToEnd();
                }
            }
            catch (WebException e) when (e.Response is HttpWebResponse hr)
            {
                status = hr.StatusCode;
                hr.Dispose();
                return null;
            }
        }

        /// <summary>Fetches a shader with Shadertoy's API. Throws with a message for the panel when that cannot be done.</summary>
        public static Shader Fetch(string link, string key)
        {
            string id = IdOf(link) ?? throw new ArgumentException("Det ser inte ut som en länk till en shader på Shadertoy, som https://www.shadertoy.com/view/XsXXDn.");
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Det behövs en API-nyckel från Shadertoy för att hämta shaders därifrån.");
            string body;
            HttpStatusCode status;
            try
            {
                body = Get("https://www.shadertoy.com/api/v1/shaders/" + id + "?key=" + Uri.EscapeDataString(key.Trim()), out status);
            }
            catch (WebException e)
            {
                throw new Exception("Kunde inte nå Shadertoy: " + e.Message);
            }
            if (body == null)
            {
                throw new Exception(status == HttpStatusCode.Forbidden
                    ? "Shadertoy nekade hämtningen (403). Antingen gäller inte nyckeln, eller så släpper webbplatsen inte in program som det här just nu. "
                      + "Klistra in koden i stället."
                    : "Shadertoy svarade " + (int)status + " " + status + ".");
            }
            Shader s;
            try
            {
                s = Shader.FromJson(body);
            }
            catch (FormatException e) when (e.Message.Contains("Shadertoy svarade"))
            {
                throw new Exception(e.Message.Contains("Shader not found")
                    ? "Shadertoy lämnar inte ut den shadern via API:t. Bara shaders som skaparen har satt till \"Public + API\" går att hämta så. Klistra in koden i stället."
                    : e.Message);
            }
            s.Origin = "shadertoy.com/view/" + id;
            if (string.IsNullOrEmpty(s.Id)) s.Id = id;
            return s;
        }

        /// <summary>Fetches the textures a shader reads into the library. Returns those that could not be had.</summary>
        public static List<string> FetchMedia(Shader s)
        {
            var missing = new List<string>();
            foreach (string m in Library.MissingMedia(s))
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create("https://www.shadertoy.com" + m);
                    req.UserAgent = Agent;
                    req.Timeout = 20000;
                    using (var resp = req.GetResponse())
                    using (var src = resp.GetResponseStream())
                    {
                        Directory.CreateDirectory(Library.MediaFolder);
                        string path = Path.Combine(Library.MediaFolder, Path.GetFileName(m));
                        string tmp = path + ".tmp";
                        using (var f = File.Create(tmp)) src.CopyTo(f);
                        if (File.Exists(path)) File.Delete(path);
                        File.Move(tmp, path);
                    }
                }
                catch (Exception e)
                {
                    Log.Write("shader media " + m + ": " + e.Message);
                    missing.Add(m);
                }
            }
            return missing;
        }
    }
}

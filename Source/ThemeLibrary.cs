using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows.Media;

namespace AnimeOrganizer
{
    [DataContract]
    internal sealed class Palette
    {
        [DataMember(Name = "id")] public string Id { get; private set; }
        [DataMember(Name = "familyId")] public string Family { get; private set; }
        [DataMember(Name = "name")] public string Name { get; private set; }
        [DataMember(Name = "description")] public string Description { get; private set; }
        [DataMember(Name = "appearance")] public string Appearance { get; private set; }
        [DataMember(Name = "tokens")] private Dictionary<string, string> Tokens { get; set; }
        internal Dictionary<string, Color> Colors { get; private set; }

        [OnDeserialized]
        private void ParseColors(StreamingContext context)
        {
            Colors = new Dictionary<string, Color>();
            foreach (var pair in Tokens)
            {
                string value = pair.Value;
                if (pair.Key == "overlay") value = "#" + value.Substring(7, 2) + value.Substring(1, 6);
                Colors.Add(pair.Key, (Color)ColorConverter.ConvertFromString(value));
            }
        }
    }

    [DataContract]
    internal sealed class ThemeLibrary
    {
        internal const string SystemDefault = "system:default";
        internal const string Dark = "system:dark";
        internal const string Light = "system:light";
        internal const string FamilyPrefix = "family:";
        [DataMember(Name = "schemaVersion")] private string SchemaVersion { get; set; }
        [DataMember(Name = "themes")] public List<Palette> Themes { get; private set; }

        internal static ThemeLibrary Empty() { return new ThemeLibrary { Themes = new List<Palette>() }; }

        internal static ThemeLibrary Load()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ThemeLibrary.json"))
            {
                var reader = new DataContractJsonSerializer(typeof(ThemeLibrary),
                    new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
                var result = (ThemeLibrary)reader.ReadObject(stream);
                if (result.SchemaVersion != "1.0.0") throw new InvalidDataException("Unsupported theme schema.");
                return result;
            }
        }

        internal Palette Resolve(string id, bool windowsDark)
        {
            if (id.StartsWith(FamilyPrefix, StringComparison.Ordinal))
                return Themes.FirstOrDefault(p => FamilyPrefix + p.Family == id &&
                    p.Appearance == (windowsDark ? "dark" : "light"));
            return Themes.FirstOrDefault(p => p.Id == id);
        }

        internal string Normalize(string id)
        {
            if (id == Dark || id == Light) return id;
            if (Themes.Any(p => p.Id == id)) return id;
            if (Themes.GroupBy(p => p.Family).Any(g => FamilyPrefix + g.Key == id && g.Count() == 2)) return id;
            return SystemDefault;
        }
    }
}

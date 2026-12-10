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
        [DataMember(Name = "name")] public string Name { get; private set; }
        [DataMember(Name = "description")] public string Description { get; private set; }
        [DataMember(Name = "appearance")] public string Appearance { get; private set; }
        [DataMember(Name = "swatches")] private Dictionary<string, string> Swatches { get; set; }
        [DataMember(Name = "roles")] private Dictionary<string, string> Roles { get; set; }
        [DataMember(Name = "treatments")] public Treatments Effects { get; private set; }
        [DataContract]
        internal sealed class Treatments
        {
            [DataMember(Name = "hover")] public string Hover { get; private set; }
            [DataMember(Name = "pressed")] public string Pressed { get; private set; }
            [DataMember(Name = "disabled")] public string Disabled { get; private set; }
            [DataMember(Name = "scrimOpacity", IsRequired = true)] public double ScrimOpacity { get; private set; }
        }
        internal Color[] Samples { get; private set; }
        internal Dictionary<string, Color> Colors { get; private set; }

        [OnDeserialized]
        private void ParseColors(StreamingContext context)
        {
            var swatches = Swatches.ToDictionary(pair => pair.Key, pair => (Color)ColorConverter.ConvertFromString(pair.Value));
            Samples = new[] { swatches["s1"], swatches["s2"], swatches["s3"], swatches["s4"], swatches["s5"] };
            Colors = Roles.ToDictionary(pair => pair.Key, pair => swatches[pair.Value]);
            var scrim = Colors["modalScrim"];
            scrim.A = Convert.ToByte(255 * Effects.ScrimOpacity);
            Colors["modalScrim"] = scrim;
        }
    }

    [DataContract]
    internal sealed class ThemeLibrary
    {
        internal const string SystemDefault = "system:default";
        internal const string Dark = "system:dark";
        internal const string Light = "system:light";
        [DataMember(Name = "schemaVersion")] private int SchemaVersion { get; set; }
        [DataMember(Name = "themes")] public List<Palette> Themes { get; private set; }

        internal static ThemeLibrary Empty() { return new ThemeLibrary { Themes = new List<Palette>() }; }

        internal static ThemeLibrary Load()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ThemeLibrary.json"))
            {
                var reader = new DataContractJsonSerializer(typeof(ThemeLibrary),
                    new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
                var result = (ThemeLibrary)reader.ReadObject(stream);
                if (result.SchemaVersion != 1 && result.SchemaVersion != 2) throw new InvalidDataException("Unsupported theme schema.");
                return result;
            }
        }

        internal Palette Resolve(string id)
        {
            return Themes.FirstOrDefault(p => p.Id == id);
        }

        internal string Normalize(string id)
        {
            if (id == Dark || id == Light) return id;
            if (Resolve(id) != null) return id;
            return SystemDefault;
        }
    }
}

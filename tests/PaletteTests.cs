// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AnimeOrganizer
{
    internal static class PaletteTests
    {
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private static void Reject(string json)
        {
            try { ColorTheme.Parse(json); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Accepted an invalid theme.");
        }

        private static void Collision(Action write)
        {
            try { write(); }
            catch (IOException) { return; }
            throw new InvalidOperationException("Overwrote an existing export.");
        }

        private static string Encode(Dictionary<string, object> entry)
        {
            return Encoding.UTF8.GetString(ThemeJson.Serialize(entry));
        }

        private static ColorTheme[] Read(string path)
        {
            var text = File.ReadAllText(path);
            var doc = ThemeJson.Parse(text);
            Check((string)doc["Source"] == "https://github.com/JramJAM", "Missing or incorrect Source.");
            return ColorTheme.Parse(text);
        }

        private static string Collection(IEnumerable<ColorTheme> themes, string key)
        {
            return Encode(new Dictionary<string, object> {
                { "Source", "https://github.com/JramJAM" }, { key, "keep" },
                { "themes", themes.Select(t => t.Definition).ToArray() }
            });
        }

        private static void IndependentFiles(string root, ColorTheme[] stock)
        {
            string dir = Directory.CreateDirectory(Path.Combine(root, "independent")).FullName;
            string choice = Path.Combine(dir, "appearance.json"), personal = Path.Combine(dir, "User Themes.json");
            string defaults = Path.Combine(dir, "JAM Themes.json"), incoming = Path.Combine(dir, "incoming.json");
            string original = Collection(stock.Take(10), "defaultExtra");
            string replacement = Collection(stock.Skip(10).Take(4), "replacementExtra");
            File.WriteAllText(defaults, original);
            var library = new PaletteLibrary(choice, defaults);
            Check(library.Themes.Length == 10 && !File.Exists(personal), "Unexpected fresh library.");
            Check(library.ImportAsync(defaults).GetAwaiter().GetResult().StartsWith("Skipped") &&
                !File.Exists(personal), "An identical import copied defaults.");
            var attributes = File.GetAttributes(defaults);
            try
            {
                File.SetAttributes(defaults, attributes | FileAttributes.ReadOnly);
                Check(library.Remove(stock[0].Id).StartsWith("Could not") && library.Themes.Length == 10 &&
                    File.ReadAllText(defaults) == original && !File.Exists(personal), "Read-only JAM removal.");
            }
            finally { File.SetAttributes(defaults, attributes); }
            File.WriteAllText(incoming, Collection(stock.Skip(14).Take(3), "importExtra"));
            Check(library.ImportAsync(incoming).GetAwaiter().GetResult().StartsWith("Added 3") &&
                library.Themes.Length == 13 && Read(personal).Length == 3 && File.ReadAllText(defaults) == original,
                "Import did not write only to the personal file.");
            var names = library.CreatePreviews(false).Select(c => c.Current.Name).ToArray();
            Check(names.SequenceEqual(names.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)), "Card order.");
            library.Select(stock[14].Id);
            string saved = File.ReadAllText(personal);
            var stale = new PaletteLibrary(choice, defaults);
            library.Remove(stock[0].Id);
            library.Remove(stock[1].Id);
            Check(stale.Remove(stock[2].Id).StartsWith("Could not") && Read(defaults).Length == 8 &&
                ThemeJson.Parse(File.ReadAllText(defaults)).ContainsKey("defaultExtra") &&
                File.ReadAllText(personal) == saved && library.Themes.Length == 11, "Default edits or stale deletion.");
            File.WriteAllText(defaults, replacement);
            library.Reload();
            Check(library.Themes.Length == 7 && library.Selected.Id == stock[14].Id &&
                library.Themes.All(t => stock.Skip(10).Take(7).Any(s => s.Id == t.Id)), "Replacing JAM left stale data.");
            File.WriteAllText(defaults, original);
            library.Reload();
            Check(library.Themes.Length == 13 && library.Selected.Id == stock[14].Id &&
                File.ReadAllText(personal) == saved, "Restoring JAM lost themes.");
            File.Delete(defaults);
            library.Reload();
            Check(library.Themes.Length == 3 && library.Selected.Id == stock[14].Id && !File.Exists(defaults),
                "Missing JAM broke personal selection.");
            File.WriteAllText(incoming, Encode(stock[0].Definition));
            Check(library.ImportAsync(incoming).GetAwaiter().GetResult().StartsWith("Added 1") &&
                !File.Exists(defaults), "Missing JAM blocked import or was regenerated.");
            File.WriteAllText(defaults, "invalid");
            library = new PaletteLibrary(choice, defaults);
            Check(library.Warning != null && library.Themes.Length == 4 && library.Selected.Id == stock[14].Id,
                "Damaged JAM blocked the healthy personal file.");
            library.Remove(stock[0].Id);
            Check(Read(personal).Length == 3 && File.ReadAllText(defaults) == "invalid", "Damaged JAM was altered.");
            File.WriteAllText(defaults, Collection(stock.Take(0), "empty"));
            library.Reload();
            Check(library.Themes.Length == 3 && library.Selected.Id == stock[14].Id, "Empty JAM broke selection.");

            File.WriteAllText(defaults, original);
            File.WriteAllText(personal, Collection(Read(personal), "personalExtra"));
            library.Reload();
            stale = new PaletteLibrary(choice, defaults);
            var changed = new Dictionary<string, object>(stock[0].Definition);
            changed["id"] = stock[0].Id.ToUpperInvariant();
            changed["name"] = stock[2].Name;
            File.WriteAllText(incoming, Encode(changed));
            Check(library.ImportAsync(incoming).GetAwaiter().GetResult().StartsWith("Added 1") &&
                library.Themes.Length == 13 && library.Themes.Single(t => t.Id == (string)changed["id"]).Name == stock[2].Name &&
                library.Themes.Any(t => t.Id == stock[2].Id) && Read(personal).Length == 4 &&
                stale.Remove(stock[0].Id).StartsWith("Could not") && File.ReadAllText(defaults) == original,
                "An override, same-name theme or stale owner was handled incorrectly.");
            string combined = Path.Combine(dir, "combined.json");
            library.Export(combined);
            var exported = ThemeJson.Parse(File.ReadAllText(combined));
            Check(Read(combined).Length == 13 && exported.ContainsKey("personalExtra") &&
                exported.ContainsKey("defaultExtra"), "Combined export lost metadata or duplicated a hidden ID.");
            library.Remove(stock[0].Id);
            Check(library.Themes.Single(t => t.Id == stock[0].Id).Name == stock[0].Name &&
                Read(personal).Length == 3 && ThemeJson.Parse(File.ReadAllText(personal)).ContainsKey("personalExtra") &&
                File.ReadAllText(defaults) == original, "Deleting an override changed the default.");
            library.Select(stock[0].Id);
            var revised = ThemeJson.Parse(Encode(stock[0].Definition));
            revised["name"] = "Revised";
            ((Dictionary<string, object>)revised["swatches"])["s1"] = "#123456";
            File.WriteAllText(defaults, "{\"themes\":[" + Encode(revised) + "]}");
            library.Reload();
            Check(library.Selected.Name == "Revised" && Encode(library.Selected.Definition).Contains("#123456") &&
                library.Themes.Length == 4, "Reload did not refresh the selected name or swatches.");
            File.WriteAllText(defaults, replacement);
            library.Reload();
            Check(library.Selected == null && library.DarkMode == null, "Missing selection did not reset.");
            File.WriteAllText(personal, "invalid");
            library.Reload();
            Check(library.Warning != null && library.Themes.Length == 4, "Damaged personal file hid JAM.");
            library.ImportAsync(incoming).GetAwaiter().GetResult();
            foreach (var item in library.Themes.ToArray()) library.Remove(item.Id);
            Check(Read(defaults).Length == 0 && File.ReadAllText(personal) == "invalid", "Clearing JAM touched damaged data.");
            File.Delete(personal);
            File.Delete(defaults);
            library.Reload();
            Collision(() => library.Export(defaults));
            Collision(() => library.Export(personal));
            library.ToggleAppearance(false, false);
            Check(library.Themes.Length == 0 && library.DarkMode == true && !File.Exists(defaults) && !File.Exists(personal),
                "Missing collections blocked manual appearance or were recreated.");
        }

        private static void ConcurrentEdits(string root, ColorTheme[] stock)
        {
            string dir = Directory.CreateDirectory(Path.Combine(root, "concurrent")).FullName;
            string choice = Path.Combine(dir, "appearance.json");
            string defaults = Path.Combine(dir, "JAM Themes.json");
            string personal = Path.Combine(dir, "User Themes.json");
            File.WriteAllText(personal, Collection(stock.Take(2), "personalExtra"));
            var left = new PaletteLibrary(choice, defaults);
            var right = new PaletteLibrary(choice, defaults);
            var writes = new[] {
                Task.Run(() => left.Remove(stock[0].Id)),
                Task.Run(() => right.Remove(stock[1].Id))
            };
            Task.WaitAll(writes);
            Check(writes.Count(t => t.Result.StartsWith("Could not")) == 1 && Read(personal).Length == 1,
                "Simultaneous edits should reject the stale snapshot.");
            left.Reload();
            Check(left.Themes.Length == 1 && left.Themes[0].Id == Read(personal).Single().Id,
                "Reopening did not pick up the winning edit.");
        }

        internal static void Run(string root)
        {
            byte[] defaults = File.ReadAllBytes(PaletteLibrary.DefaultPath);
            string dir = Directory.CreateDirectory(Path.Combine(root, "palettes")).FullName;
            string legacy = Path.Combine(dir, "themes.local.json");
            string choice = Path.Combine(dir, "appearance.json");
            string combined = Path.Combine(dir, "color-themes-v1.local.json");
            string file = Path.Combine(dir, "User Themes.json");
            string jam = Path.Combine(dir, "JAM Themes.json");
            File.WriteAllBytes(jam, defaults);
            var stock = Read(PaletteLibrary.DefaultPath).OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            IndependentFiles(root, stock);
            ConcurrentEdits(root, stock);
            var old = new Dictionary<string, object>(stock[0].Definition);
            old["name"] = "Legacy copy";
            old["schemaVersion"] = new ThemeJson.Number("2");
            string legacyText = "{\"schemaVersion\":2,\"themes\":[" + Encode(old) + "]}";
            File.WriteAllText(legacy, legacyText);
            File.WriteAllText(combined, legacyText);
            LocalData.Write(choice, "custom:" + stock[0].Id);
            var library = new PaletteLibrary(choice, jam);
            Check(library.Warning == null && library.Selected == null && library.DarkMode == null &&
                library.Themes.Length == stock.Length && library.CreatePreviews(true).Count * 2 == stock.Length &&
                library.Themes.Select(t => t.Name).SequenceEqual(stock.Select(t => t.Name)) &&
                !File.Exists(file), "The first upgrade read or copied a legacy collection.");
            var fresh = new PaletteLibrary(Path.Combine(dir, "fresh", "appearance.json"), jam);
            Check(fresh.Themes.Select(t => t.Id).SequenceEqual(stock.Select(t => t.Id)), "Fresh default IDs.");
            var cards = library.CreatePreviews(false);
            Check(cards.All(c => !c.Current.Dark && c.Alternate.Dark) &&
                cards.First().Current.Name == "Apple" && cards.Last().Current.Name == "Vanilla", "Pair order.");
            var card = cards[0];
            card.Toggle();
            Check(library.Selected == null && !card.FollowMode(false) && library.CreatePreviews(false, cards)[0].Current.Dark,
                "A preview applied or reset prematurely.");
            library.Select(card.Current.Id.ToUpperInvariant());
            library.ToggleAppearance(true, false);
            Check(library.Selected == card.Alternate && new PaletteLibrary(choice, jam).Selected.Id == card.Alternate.Id,
                "Paired selection did not persist.");
            library.ToggleAppearance(false, true);
            Check(library.Selected == null && library.DarkMode == null, "System Default reset.");
            library.ToggleAppearance(false, false);
            Check(new PaletteLibrary(choice, jam).DarkMode == true, "Manual mode persistence.");

            string single = Path.Combine(dir, "single.json"), pair = Path.Combine(dir, "pair.json");
            string all = Path.Combine(dir, "all.json");
            library.Export(single, card.Current);
            library.Export(pair, card.Current, true);
            library.Export(all);
            Check(Read(single).Single().PairedThemeId == card.Alternate.Id &&
                Read(pair).Select(t => t.Dark).SequenceEqual(new[] { false, true }) &&
                Read(all).Select(t => t.Id).SequenceEqual(stock.Select(t => t.Id)), "Export order or links.");
            Collision(() => library.Export(all, card.Current));
            string light = Path.Combine(dir, "Apple Light.json"), dark = Path.Combine(dir, "Apple Dark.json");
            File.WriteAllText(dark, "keep");
            Collision(() => library.ExportSeparate(dir, card.Current));
            Check(!File.Exists(light) && File.ReadAllText(dark) == "keep", "A split export partially replaced data.");
            File.Delete(dark);
            library.ExportSeparate(dir, card.Current);
            Check(Read(light).Single().PairedThemeId == Read(dark).Single().Id, "Split export lost a link.");
            library.Remove(card.Current.Id);
            library.Select(card.Alternate.Id);
            library.ToggleAppearance(false, false);
            Check(library.Selected == null && library.DarkMode == true, "Unpaired toggle.");
            Check(library.ImportAsync(pair).GetAwaiter().GetResult().Contains("Skipped 1") &&
                library.Themes.Length == stock.Length && Read(file).Length == 1, "Duplicate import.");
            Check(library.ImportAsync(dark).GetAwaiter().GetResult().StartsWith("Skipped"), "Repeated import.");
            string split = Directory.CreateDirectory(Path.Combine(dir, "split")).FullName;
            var cross = library.Themes.Single(t => t.Id == card.Current.Id);
            library.Export(Path.Combine(split, "pair.json"), cross, true);
            library.ExportSeparate(split, cross);
            Check(Read(Path.Combine(split, "pair.json")).Select(t => t.Dark).SequenceEqual(new[] { false, true }) &&
                Read(Path.Combine(split, "Apple Light.json")).Single().PairedThemeId ==
                Read(Path.Combine(split, "Apple Dark.json")).Single().Id, "Cross-file pair exports.");

            old["id"] = "additional";
            old["pairedThemeId"] = stock[0].Id;
            old["description"] = "";
            old.Remove("scrimOpacity");
            old["treatments"] = ThemeJson.Parse("{\"hover\":\"bold\",\"scrimOpacity\":0,\"Source\":\"nested\"}");
            old["extra"] = ThemeJson.Parse("{\"n\":1.2345678901234567890123456789,\"schemaVersion\":99}");
            string sample = Encode(old);
            string incoming = Path.Combine(dir, "incoming.json");
            File.WriteAllText(incoming, sample);
            Check(library.ImportAsync(incoming).GetAwaiter().GetResult().StartsWith("Added 1"), "Standalone import.");
            library.Select("ADDITIONAL");
            library.Remove(stock[1].Id);
            var next = new PaletteLibrary(choice, jam);
            Check(next.Selected.Id == "additional" && next.Selected.ScrimOpacity == 0 && next.Partner(next.Selected) == null &&
                next.Themes.Length == stock.Length && !next.Themes.Any(t => t.Id == stock[1].Id), "Relaunch lost edits or reinstalled a removal.");
            var saved = Encode(next.Selected.Definition);
            Check(!saved.Contains("description") && !saved.Contains("hover") && saved.Contains("nested") &&
                saved.Contains("1.2345678901234567890123456789") && saved.Contains("99"), "Metadata round trip.");
            Check(File.ReadAllText(legacy) == legacyText && File.ReadAllText(combined) == legacyText &&
                LocalData.Read<string>(choice) == "custom:" + stock[0].Id &&
                File.ReadAllText(incoming) == sample && defaults.SequenceEqual(File.ReadAllBytes(PaletteLibrary.DefaultPath)),
                "Changed original data.");
            next.Remove("additional");
            Check(new PaletteLibrary(choice, jam).Selected == null && next.DarkMode == null, "Active removal.");
            Check(library.Remove("additional").StartsWith("Could not") && library.Selected != null, "Stale file protection.");
            foreach (string invalid in new[] { "-1e-600", "1.00000000000000000000001", "null", "\"0.5\"", "01" })
                Reject(sample.Replace("\"scrimOpacity\": 0", "\"scrimOpacity\": " + invalid));
            Reject(sample.Replace("\"roles\":", "\"unused\":"));
            Reject(sample.Replace("\"navigationFocus\":", "\"missing\":"));
            Reject(sample.Replace("\"hover\":", "\"h\\u006fver\":1,\"hover\":"));
            Reject(sample.Replace("\"schemaVersion\": 2", "\"schemaVersion\": 3"));
            Reject("{\"themes\":[" + sample + "," + sample.Replace("additional", "Additional") + "]}");
            next.Remove(card.Current.Id);
            Check(Read(file).Length == 0, "Clearing personal themes did not leave a valid empty collection.");
            Console.WriteLine("Independent JAM and personal files, pairing, validation, persistence and exports passed.");
        }
    }
}

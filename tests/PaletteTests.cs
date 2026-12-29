// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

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

        internal static void Run(string root)
        {
            byte[] defaults = File.ReadAllBytes(PaletteLibrary.DefaultPath);
            using (var sha = SHA256.Create())
                Check(BitConverter.ToString(sha.ComputeHash(defaults)).Replace("-", "") ==
                    "DF238752347D2EE49EBA945CB3367971075F4983D7BC2478371C96F78CB1CC0F", "Bundled JAM Themes changed.");
            string dir = Directory.CreateDirectory(Path.Combine(root, "palettes")).FullName;
            string legacy = Path.Combine(dir, "themes.local.json");
            string choice = Path.Combine(dir, "appearance.json");
            string file = Path.Combine(dir, "color-themes-v1.local.json");
            var stock = Read(PaletteLibrary.DefaultPath);
            var old = new Dictionary<string, object>(stock[0].Definition);
            old["name"] = "Legacy copy";
            old["schemaVersion"] = new ThemeJson.Number("2");
            string legacyText = "{\"schemaVersion\":2,\"themes\":[" + Encode(old) + "]}";
            File.WriteAllText(legacy, legacyText);
            LocalData.Write(choice, "custom:" + stock[0].Id);
            var library = new PaletteLibrary(choice);
            Check(library.Warning == null && library.Selected == null && library.DarkMode == null &&
                library.Themes.Length == 26 && library.CreatePreviews(true).Count == 13 &&
                library.Themes.Select(t => t.Name).SequenceEqual(stock.Select(t => t.Name)) &&
                Read(file).Length == 26, "The first upgrade did not replace the legacy collection.");
            var fresh = new PaletteLibrary(Path.Combine(dir, "fresh", "appearance.json"));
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
            Check(library.Selected == card.Alternate && new PaletteLibrary(choice).Selected.Id == card.Alternate.Id,
                "Paired selection did not persist.");
            library.ToggleAppearance(false, true);
            Check(library.Selected == null && library.DarkMode == null, "System Default reset.");
            library.ToggleAppearance(false, false);
            Check(new PaletteLibrary(choice).DarkMode == true, "Manual mode persistence.");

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
                library.Themes.Length == 26, "Duplicate import.");
            Check(library.ImportAsync(dark).GetAwaiter().GetResult().StartsWith("Skipped"), "Repeated import.");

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
            var next = new PaletteLibrary(choice);
            Check(next.Selected.Id == "additional" && next.Selected.ScrimOpacity == 0 && next.Partner(next.Selected) == null &&
                next.Themes.Length == 26 && !next.Themes.Any(t => t.Id == stock[1].Id), "Relaunch lost edits or reinstalled a removal.");
            var saved = Encode(next.Selected.Definition);
            Check(!saved.Contains("description") && !saved.Contains("hover") && saved.Contains("nested") &&
                saved.Contains("1.2345678901234567890123456789") && saved.Contains("99"), "Metadata round trip.");
            Check(File.ReadAllText(legacy) == legacyText && LocalData.Read<string>(choice) == "custom:" + stock[0].Id &&
                File.ReadAllText(incoming) == sample && defaults.SequenceEqual(File.ReadAllBytes(PaletteLibrary.DefaultPath)),
                "Changed original data.");
            next.Remove("additional");
            Check(new PaletteLibrary(choice).Selected == null && next.DarkMode == null, "Active removal.");
            Check(library.Remove("additional").StartsWith("Could not") && library.Selected != null, "Stale file protection.");
            foreach (string invalid in new[] { "-1e-600", "1.00000000000000000000001", "null", "\"0.5\"", "01" })
                Reject(sample.Replace("\"scrimOpacity\": 0", "\"scrimOpacity\": " + invalid));
            Reject(sample.Replace("\"roles\":", "\"unused\":"));
            Reject(sample.Replace("\"navigationFocus\":", "\"missing\":"));
            Reject(sample.Replace("\"hover\":", "\"h\\u006fver\":1,\"hover\":"));
            Reject(sample.Replace("\"schemaVersion\": 2", "\"schemaVersion\": 3"));
            Reject("{\"themes\":[" + sample + "," + sample.Replace("additional", "Additional") + "]}");
            File.WriteAllText(file, "invalid");
            var damaged = new PaletteLibrary(choice);
            damaged.ToggleAppearance(false, false);
            Check(damaged.Warning != null && damaged.Themes.Length == 0 && damaged.DarkMode == true &&
                damaged.ImportAsync(single).GetAwaiter().GetResult() == damaged.Warning &&
                File.ReadAllText(file) == "invalid", "Damaged library lost or blocked manual modes.");
            Console.WriteLine("JAM Themes upgrade, pairing, validation, persistence and exports passed.");
        }
    }
}

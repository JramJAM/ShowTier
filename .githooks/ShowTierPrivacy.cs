// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

// Loaded by the Windows Git and package checks. Data stays in this process.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

public sealed class ShowTierPrivacy
{
    [DataContract] sealed class Settings
    {
        [DataMember(IsRequired=true)] public Preset[] Presets { get; set; }
        [DataMember] public string Selected { get; set; }
    }
    [DataContract] sealed class Preset
    {
        [DataMember(IsRequired=true)] public string Name { get; set; }
        [DataMember(IsRequired=true)] public string[] Paths { get; set; }
    }
    [DataContract] sealed class Move
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Batch { get; set; }
        [DataMember] public string StartedUtc { get; set; }
        [DataMember] public string Show { get; set; }
        [DataMember] public string Original { get; set; }
        [DataMember] public string Destination { get; set; }
        [DataMember] public string Fingerprint { get; set; }
        [DataMember] public string Note { get; set; }
    }
    [DataContract] sealed class Episode
    {
        [DataMember(IsRequired=true)] public string Path { get; set; }
    }

    static T Read<T>(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var reader = new StreamReader(stream, new System.Text.UTF8Encoding(false, true), true))
        using (var json = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(reader.ReadToEnd())))
            return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(json);
    }

    static string Normalize(string text)
    {
        text = text.ToLowerInvariant().Replace('\\', '/');
        return text.Contains("//") ? Regex.Replace(text, "/{2,}", "/") : text;
    }

    static string Required(string value)
    {
        if (String.IsNullOrWhiteSpace(value)) throw new InvalidDataException();
        return Normalize(value.Trim());
    }

    readonly HashSet<string> literals = new HashSet<string>();
    readonly HashSet<string> shortValues = new HashSet<string>();
    sealed class Term
    {
        public string Value;
        public Regex Pattern, Context;
        public bool BuiltIn;
    }
    readonly List<Term> terms = new List<Term>();

    // Bucket by a short prefix. Even large caches need a single pass over
    // each encoding, without building a regex from thousands of private paths.
    readonly List<string>[] prefixes = new List<string>[65536];
    static int Prefix(string text, int i)
    {
        return (text[i] * 997 + text[i+1] * 101 + text[i+2] * 11 + text[i+3]) & 65535;
    }

    void Label(string name)
    {
        string label = Required(name);
        if (label != "anime library") literals.Add(label);
    }

    void Location(string value, bool cache)
    {
        string path = Required(value);
        if (!Regex.IsMatch(path, @"^[a-z]:/$")) path = path.TrimEnd('/');
        if (path.Length == 0) throw new InvalidDataException();
        int end = path.LastIndexOf('/');
        if (end < 1 || path[end-1] == ':') { literals.Add(path); return; }
        // A move contains root/show. An episode can have any number of
        // season/subfolder components. Keep all possible local parent roots.
        do {
            path = path.Substring(0, end);
            if (path.EndsWith(":") || path == "/") break;
            if (cache && path.StartsWith("/") && path.LastIndexOf('/') == 0) break;
            literals.Add(path);
            end = path.LastIndexOf('/');
        } while (cache && end > 0);
    }

    void Identifier(string value)
    {
        Guid id = Guid.Parse(Required(value));
        literals.Add(id.ToString("N"));
        literals.Add(id.ToString("D"));
    }

    void Timestamp(string value)
    {
        string time = Required(value);
        literals.Add(time);
        Match date = Regex.Match(time, @"^/date\((-?\d+)(?:[+-]\d{4})?\)/$");
        DateTimeOffset instant = date.Success
            ? DateTimeOffset.FromUnixTimeMilliseconds(Int64.Parse(date.Groups[1].Value, CultureInfo.InvariantCulture))
            : DateTimeOffset.Parse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        string epoch = instant.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        if (epoch.Length >= 10) literals.Add(epoch);
        foreach (DateTime dt in new[] { instant.UtcDateTime, instant.LocalDateTime }) {
            literals.Add(dt.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture).ToLowerInvariant());
            literals.Add(dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            // Move History displays local time with the current user's short
            // date and time pattern. Also catch default clipboard conversions.
            foreach (CultureInfo culture in new[] { CultureInfo.CurrentCulture, CultureInfo.InvariantCulture }) {
                literals.Add(Normalize(dt.ToString("g", culture)));
                literals.Add(Normalize(dt.ToString("G", culture)));
            }
        }
    }

    void HistoryText(string value, bool note, string vocabulary)
    {
        string text = Required(value);
        string token = Regex.Escape(text);
        bool single = Regex.IsMatch(text, @"^\w+$");
        string pattern = single ? @"(?<!\w)" + token + @"(?!\w)" : token;
        // A title can also be ordinary prose and error notes can be the
        // application's own messages. Only the reviewed public source counts.
        bool common = note ? (text == "canceled." || text == "verified the folder location after an interrupted operation." ||
                              Regex.IsMatch(vocabulary, @"throw new \w+exception\(""" + token + @"""\);"))
                           : single && Regex.IsMatch(vocabulary, pattern);
        if (common) {
            string context = note ? "(?<!\")" + token + "(?!\")"
                : @"(?:^\s*" + token + @"\s*$|[""'`]" + token + @"[""'`]|/" + token +
                  @"(?!\w)|(?:show|title|series|name|anime)\b[""']?\s*[:=]\s*" + token + @"(?!\w))";
            terms.Add(new Term { Value = text, Pattern = new Regex(pattern),
                Context = new Regex(context, RegexOptions.Multiline), BuiltIn = note });
        } else if (single) terms.Add(new Term { Value = text, Pattern = new Regex(pattern) });
        else literals.Add(text);
    }

    public ShowTierPrivacy(string root, string publicSource)
    {
        string file = Path.Combine(root, "presets.json");
        if (Exists(file)) {
            Settings settings = Read<Settings>(file);
            if (!String.IsNullOrWhiteSpace(settings.Selected)) Label(settings.Selected);
            foreach (var preset in settings.Presets) {
                Label(preset.Name);
                if (preset.Paths.Length != 3 && preset.Paths.Length != 4) throw new InvalidDataException();
                foreach (string path in preset.Paths)
                    if (path.Trim().Length > 0) {
                        string location = Required(path);
                        literals.Add(Regex.IsMatch(location, @"^[a-z]:/$") ? location : location.TrimEnd('/'));
                    }
            }
        }
        string history = Path.Combine(root, "MoveHistory");
        if (Exists(history)) {
            string vocabulary = Normalize(publicSource);
            HashSet<string> shows = new HashSet<string>(), notes = new HashSet<string>();
            foreach (string record in Directory.EnumerateFiles(history, "*.json")) {
                Move move = Read<Move>(record);
                Identifier(move.Id);
                Identifier(move.Batch);
                Timestamp(move.StartedUtc);
                literals.Add(Required(move.Fingerprint));
                Location(move.Original, false);
                Location(move.Destination, false);
                if (shows.Add(move.Show)) HistoryText(move.Show, false, vocabulary);
                if (!String.IsNullOrWhiteSpace(move.Note) && notes.Add(move.Note))
                    HistoryText(move.Note, true, vocabulary);
            }
        }
        file = Path.Combine(root, "episode-durations-v1.json");
        if (Exists(file))
            foreach (Episode entry in Read<Episode[]>(file)) Location(entry.Path, true);
        foreach (string value in literals) {
            if (value.Length == 0) throw new InvalidDataException();
            if (value.Length < 4) { shortValues.Add(value); continue; }
            int key = Prefix(value, 0);
            if (prefixes[key] == null) prefixes[key] = new List<string>();
            prefixes[key].Add(value);
        }
    }

    static bool Exists(string path)
    {
        try { File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    static readonly Regex escaped = new Regex(@"\\u([a-fA-F0-9]{4})|\\[""/]");
    public static string Decode(string text)
    {
        return escaped.Replace(text, m => m.Groups[1].Success
            ? ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString() : m.Value.Substring(1));
    }

    public bool ContainsPrivate(string text, bool messageOrName, bool binary = false)
    {
        string clean = Normalize(text);
        foreach (string value in shortValues) if (clean.Contains(value)) return true;
        for (int i = 0; i + 4 <= clean.Length; i++) {
            var bucket = prefixes[Prefix(clean, i)];
            if (bucket == null) continue;
            foreach (string value in bucket)
                if (clean.Length - i >= value.Length &&
                    String.CompareOrdinal(clean, i, value, 0, value.Length) == 0) return true;
        }
        foreach (Term term in terms) {
            if ((binary && term.BuiltIn) || !clean.Contains(term.Value)) continue;
            Regex check = messageOrName || term.Context == null ? term.Pattern : term.Context;
            if (check.IsMatch(clean)) return true;
        }
        return false;
    }
}

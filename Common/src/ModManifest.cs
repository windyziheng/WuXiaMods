// ModManifest.cs - shared mods.txt parser/writer (line order = load order).
//
// Part of the COMMON layer. The native Shim has its own battle-tested parser;
// this is the managed-side counterpart used by the ModManager mod to inspect
// and rewrite the manifest (reorder / add / remove) while preserving comments.
// Deliberately free of UnityEngine references.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WuxiaMod
{
    public sealed class ManifestEntry
    {
        public string Folder;
        public string Dll;          // payload path relative to Mods\
        public string Namespace;    // Bootstrap namespace
        public int LineIndex = -1;  // raw file line index (-1 = synthesized)
    }

    public static class ModManifest
    {
        public static string ManifestPath(string modsDir)
        {
            return Path.Combine(modsDir, "mods.txt");
        }

        public static List<ManifestEntry> Read(string modsDir)
        {
            List<ManifestEntry> entries = new List<ManifestEntry>();
            string path = ManifestPath(modsDir);
            if (!File.Exists(path)) return entries;
            string[] raw = File.ReadAllLines(path);
            for (int i = 0; i < raw.Length; i++)
            {
                string line = raw[i].Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split('|');
                if (p.Length != 3) continue;
                ManifestEntry e = new ManifestEntry();
                e.Folder = p[0].Trim();
                e.Dll = p[1].Trim();
                e.Namespace = p[2].Trim();
                e.LineIndex = i;
                if (e.Folder.Length == 0 || e.Dll.Length == 0 || e.Namespace.Length == 0) continue;
                entries.Add(e);
            }
            return entries;
        }

        public static ManifestEntry Find(string modsDir, string folder)
        {
            foreach (ManifestEntry e in Read(modsDir))
                if (string.Equals(e.Folder, folder, StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }

        // Rewrite the manifest with the given entry order. Leading comment/blank
        // lines (the header block) stay on top, trailing comment lines stay at the
        // bottom; entry lines are emitted in the supplied order. Entries unknown
        // to the file are appended. Comment lines interleaved between entries are
        // preserved in the trailing block (rare; documented in design.md).
        public static void WriteOrder(string modsDir, List<ManifestEntry> order)
        {
            string path = ManifestPath(modsDir);
            List<string> header = new List<string>();
            List<string> tail = new List<string>();
            List<string> interleaved = new List<string>();
            if (File.Exists(path))
            {
                string[] raw = File.ReadAllLines(path);
                int first = -1, last = -1;
                for (int i = 0; i < raw.Length; i++)
                {
                    string line = raw[i].Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    if (line.Split('|').Length != 3) continue;
                    if (first < 0) first = i;
                    last = i;
                }
                for (int i = 0; i < raw.Length; i++)
                {
                    string line = raw[i].Trim();
                    bool isEntry = line.Length > 0 && line[0] != '#' && line.Split('|').Length == 3;
                    if (isEntry) continue;
                    if (first < 0 || i < first) header.Add(raw[i]);
                    else if (i > last) tail.Add(raw[i]);
                    else interleaved.Add(raw[i]);
                }
            }
            else
            {
                header.Add("# Tale of Wuxia mod manifest - read by Shim.dll (the shared native entry) at startup.");
                header.Add("# One line per mod:  <folder>|<payload path relative to Mods\\>|<Bootstrap namespace>");
                header.Add("#   - order = load order; rewritten by the in-game ModManager");
            }

            List<string> outp = new List<string>();
            outp.AddRange(header);
            foreach (ManifestEntry e in order)
                outp.Add(e.Folder + "|" + e.Dll + "|" + e.Namespace);
            outp.AddRange(interleaved);
            outp.AddRange(tail);
            Directory.CreateDirectory(modsDir);
            File.WriteAllLines(path, outp.ToArray(), new UTF8Encoding(false));
        }

        public static void Add(string modsDir, ManifestEntry e)
        {
            if (Find(modsDir, e.Folder) != null) return;
            List<ManifestEntry> order = Read(modsDir);
            order.Add(e);
            WriteOrder(modsDir, order);
        }

        public static void Remove(string modsDir, string folder)
        {
            List<ManifestEntry> order = Read(modsDir);
            for (int i = order.Count - 1; i >= 0; i--)
                if (string.Equals(order[i].Folder, folder, StringComparison.OrdinalIgnoreCase))
                    order.RemoveAt(i);
            WriteOrder(modsDir, order);
        }
    }
}
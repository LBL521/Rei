using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace Shelf
{
    internal sealed class TileEntry
    {
        public string Name, Path;
        public bool Folder, Shared, Link, Personal, External;
        public int Group;
    }

    // A read-only snapshot of both desktop directories. No links are resolved and
    // no file contents are opened when building or revalidating the snapshot.
    internal sealed class Inventory
    {
        public readonly List<TileEntry> All = new List<TileEntry>();
        public int Skipped;

        // Original Groups.Classify categories -> 学业、创作、软件、娱乐、其他.
        static readonly int[] Buckets = { 0, 1, 0, 2, 2, 3, 4, 4 };
        const FileAttributes Hidden = FileAttributes.Hidden | FileAttributes.System;
        const FileAttributes Unsafe = FileAttributes.ReparsePoint | FileAttributes.Device |
            FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000;

        static bool Local(string path)
        {
            return path != null && path.Length >= 3 &&
                ((path[0] >= 'a' && path[0] <= 'z') || (path[0] >= 'A' && path[0] <= 'Z')) &&
                path[1] == ':' && path[2] == '\\' &&
                path.IndexOf(':', 2) < 0 && path.IndexOf('/') < 0 &&
                String.Equals(path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
        }

        // Public\Desktop is normally hidden. A known desktop directory may be
        // hidden, but individual hidden or system items are always omitted.
        static bool ValidDirectory(string path, bool visibleOnly)
        {
            if (!Local(path)) return false;
            var type = new DriveInfo(Path.GetPathRoot(path)).DriveType;
            if (type != DriveType.Fixed && type != DriveType.Removable) return false;
            FileAttributes blocked = visibleOnly ? Unsafe | Hidden : Unsafe;
            int end = 2;
            do {
                end = path.IndexOf('\\', end + 1);
                FileAttributes attr = File.GetAttributes(end < 0 ? path : path.Substring(0, end));
                if ((attr & (blocked | FileAttributes.Directory)) != FileAttributes.Directory) return false;
            } while (end >= 0);
            return true;
        }

        static bool Ignore(string name)
        {
            return String.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("~$", StringComparison.Ordinal);
        }

        static bool AccessError(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException ||
                   ex is NotSupportedException || ex is System.Security.SecurityException;
        }

        static int Compare(TileEntry a, TileEntry b)
        {
            int delta = a.Group.CompareTo(b.Group);
            if (delta == 0) delta = a.Personal.CompareTo(b.Personal);
            if (delta == 0) delta = b.Link.CompareTo(a.Link);
            if (delta == 0) delta = b.Folder.CompareTo(a.Folder);
            if (delta == 0) delta = StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
            if (delta == 0) delta = a.Shared.CompareTo(b.Shared);
            return delta != 0 ? delta : String.CompareOrdinal(a.Path, b.Path);
        }

        public static Inventory Read()
        {
            return Read(Catalog.Folder(false), Catalog.Folder(true));
        }

        public static Inventory Read(string personal, string shared)
        {
            var result = new Inventory();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            result.AddDirectory(personal, false, seen);
            result.AddDirectory(shared, true, seen);
            result.All.Sort(Compare);
            return result;
        }

        void AddDirectory(string root, bool shared, HashSet<string> seen)
        {
            if (String.IsNullOrEmpty(root)) return;
            try {
                if (root.Length > 3) root = root.TrimEnd('\\');
                if (!ValidDirectory(root, false)) { Skipped++; return; }
                foreach (FileSystemInfo f in new DirectoryInfo(root).EnumerateFileSystemInfos()) {
                    try {
                        var attr = f.Attributes;
                        if ((attr & Hidden) != 0 || Ignore(f.Name)) continue;
                        if ((attr & Unsafe) != 0 || !Local(f.FullName)) { Skipped++; continue; }
                        if (!seen.Add(f.FullName)) continue;
                        All.Add(Describe(f.FullName, (attr & FileAttributes.Directory) != 0, shared, false));
                    } catch (Exception ex) {
                        if (!AccessError(ex)) throw;
                        Skipped++;
                    }
                }
            } catch (Exception ex) {
                if (!AccessError(ex)) throw;
                Skipped++;
            }
        }

        // Syntactic check only. Loading a saved reference must not access its
        // target, which may have gone offline or been removed between sessions.
        internal static string DropPath(string path)
        {
            try {
                if (String.IsNullOrWhiteSpace(path)) return null;
                path = path.TrimEnd('\\');
                if (path.Length <= 3 || !Local(path) || path.IndexOfAny(new[]{'*','?'}) >= 0 ||
                    Ignore(Path.GetFileName(path))) return null;
                foreach (var part in path.Substring(3).Split('\\'))
                    if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ")) return null;
                return path;
            } catch (Exception ex) {
                if (!AccessError(ex)) throw;
                return null;
            }
        }

        internal static TileEntry Describe(string path, bool folder, bool shared, bool external)
        {
            var entry = new Entry(path, folder);
            return new TileEntry {
                Name = String.IsNullOrWhiteSpace(entry.Label) ? entry.Name : entry.Label,
                Path = entry.FullPath, Folder = folder, Shared = shared,
                Link = entry.Link, Personal = entry.DefaultGroup == 6, External = external,
                Group = external ? 4 : Buckets[entry.DefaultGroup]
            };
        }

        static bool Inspect(string path, out bool folder)
        {
            folder = false;
            try {
                if (String.IsNullOrEmpty(path) || DropPath(path) != path ||
                    !ValidDirectory(Path.GetDirectoryName(path), false)) return false;
                var attr = File.GetAttributes(path);
                folder = (attr & FileAttributes.Directory) != 0;
                return (attr & (Hidden | Unsafe)) == 0;
            } catch (Exception ex) {
                if (!AccessError(ex)) throw;
                return false;
            }
        }

        // The desktop watcher may not have delivered the creation event yet.
        internal static TileEntry Dropped(string path)
        {
            bool folder;
            if (!Inspect(path, out folder)) return null;
            string root = Path.GetDirectoryName(path);
            bool shared = String.Equals(root, Catalog.Folder(true), StringComparison.OrdinalIgnoreCase);
            bool personal = String.Equals(root, Catalog.Folder(false), StringComparison.OrdinalIgnoreCase);
            return Describe(path, folder, shared, !shared && !personal);
        }

        // Re-check every path component on an explicit user action. A stale
        // reference is never allowed to silently change from a folder to a file.
        public static bool Available(TileEntry item)
        {
            if (item == null) return false;
            try {
                string path = item.Path;
                if (!item.External && (!Local(path) || !String.Equals(Path.GetDirectoryName(path),
                    Catalog.Folder(item.Shared), StringComparison.OrdinalIgnoreCase))) return false;
                bool folder;
                return Inspect(path, out folder) && folder == item.Folder;
            } catch (Exception ex) {
                if (!AccessError(ex)) throw;
                return false;
            }
        }

        public static string Papers
        {
            get {
                try {
                    string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    if (String.IsNullOrEmpty(docs)) return null;
                    string path = Path.Combine(docs, "论文资料");
                    return ValidDirectory(path, true) ? path : null;
                } catch (Exception ex) {
                    if (!AccessError(ex)) throw;
                    return null;
                }
            }
        }

        public static void OpenPapers()
        {
            string path = Papers;
            if (path == null) throw new DirectoryNotFoundException("无法访问「论文资料」文件夹。");
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (String.IsNullOrEmpty(windows)) throw new DirectoryNotFoundException("找不到系统目录。");
            var explorer = Path.Combine(windows, "explorer.exe");
            using (Process.Start(new ProcessStartInfo(explorer, "\"" + path + "\"") {
                UseShellExecute = false
            })) { }
        }
    }
}

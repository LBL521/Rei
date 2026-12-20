// Compile as a separate console program together with Inventory.cs, Groups.cs, Catalog.cs.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Shelf
{
    internal static class InventoryTests
    {
        static int passed;
        static void Check(bool value, string test)
        {
            if (!value) throw new InvalidOperationException(test);
            passed++;
        }

        static void Run(string root)
        {
            string own = Directory.CreateDirectory(Path.Combine(root, "个人")).FullName;
            string shared = Directory.CreateDirectory(Path.Combine(root, "公共")).FullName;
            File.SetAttributes(shared, File.GetAttributes(shared) | FileAttributes.Hidden);
            string folder = Directory.CreateDirectory(Path.Combine(own, "课程资料")).FullName;
            foreach (string name in new [] {
                "学生会.docx", "视频.mp4", "示例.LNK", "Codex.URL", "游戏.lnk", "合同.pdf", "杂项.txt",
                "desktop.ini", "~$问卷.docx", "hidden.txt", "system.txt", "课程资料\\inside.txt"
            }) File.WriteAllText(Path.Combine(own, name), "sample");
            File.WriteAllText(Path.Combine(shared, "示例.LNK"), "sample");
            File.SetAttributes(Path.Combine(own, "hidden.txt"), FileAttributes.Hidden);
            File.SetAttributes(Path.Combine(own, "system.txt"), FileAttributes.System);
            var times = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .ToDictionary(p => p, File.GetLastWriteTimeUtc);
            var inventory = Inventory.Read(own, shared);
            var entries = inventory.All;
            Check(inventory.Skipped == 0 && entries.Count == 9, "visible first level only");
            Check(entries.All(x => !Inventory.Available(x)), "test roots cannot grant shell access");
            Check(entries.Single(x => x.Folder).Path == folder, "directory path");
            Check(entries.Select(x => x.Group).SequenceEqual(new[]{0,0,1,2,2,2,3,4,4}), "bucket order");
            Check(entries.Count(x=>x.Link) == 4, "link formats");
            Check(entries.Single(x=>x.Shared).Name == "示例", "shared hidden desktop");
            Check(entries.Count(x=>x.Name == "示例") == 2, "same name but different paths");
            Check(entries.First(x=>x.Name == "示例").Shared == false, "personal first on ties");
            Check(entries.Single(x=>x.Personal).Name == "合同.pdf", "private flag");
            Check(entries.Single(x=>x.Name == "Codex").Group == 2, "developer category");
            Check(entries.Single(x=>x.Name == "学生会.docx").Group == 0, "campus category");
            Check(entries.Single(x=>x.Name == "视频.mp4").Group == 1, "media category");
            Check(entries.Single(x=>x.Name == "游戏").Group == 3, "game category");
            Check(Inventory.Read(own, own + "\\").All.Count == 8, "same root duplicate");
            Check(Inventory.Read(null, null).All.Count == 0, "empty roots");
            var partial = Inventory.Read(Path.Combine(root, "missing"), shared);
            Check(partial.Skipped == 1 && partial.All.Single().Shared, "one missing root");
            Check(!Inventory.Available(null) && !Inventory.Available(new TileEntry()), "null entries");
            foreach (string bad in new[]{"relative", @"\\invalid\not-a-real-folder", @"C:\x:y",
                @"C:\x\..\temp", @"D:/x", @"\\?\D:\fixture\fake"}) {
                Check(!Inventory.Available(new TileEntry{ Path=bad }), "path rejected");
            }
            Check(times.Count == Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length &&
                  times.All(kv => File.Exists(kv.Key) && File.GetLastWriteTimeUtc(kv.Key) == kv.Value),
                "file names and modification times unchanged");
        }

        public static void Main(string[] args)
        {
            string parent = Path.GetFullPath(Path.GetTempPath());
            string name = "ShelfFixture-" + Guid.NewGuid().ToString("N");
            string root = Path.GetFullPath(Path.Combine(parent, name));
            if (!String.Equals(Path.GetDirectoryName(root), parent.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(root) != name || Directory.Exists(root)) throw new InvalidOperationException();
            Directory.CreateDirectory(root);
            try { Run(root); }
            finally {
                if (Directory.Exists(root) && (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0)
                    Directory.Delete(root, true);
            }
            Console.WriteLine("Synthetic checks: " + passed);
            if (!args.Contains("--counts")) return;
            var live = Inventory.Read();
            int valid = live.All.Count(Inventory.Available);
            Console.WriteLine("Desktop {0}, public {1}, groups [{2}], private {3}, available {4}, skipped {5}, papers {6}",
                live.All.Count, live.All.Count(x=>x.Shared),
                String.Join(", ", Enumerable.Range(0,5).Select(i=>live.All.Count(x=>x.Group==i))),
                live.All.Count(x=>x.Personal), valid, live.Skipped, Inventory.Papers != null);
        }
    }
}

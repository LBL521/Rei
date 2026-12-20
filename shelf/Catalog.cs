using System;
using System.IO;

namespace Shelf
{
    internal sealed class Entry
    {
        public readonly string FullPath, Name, Label;
        public readonly bool Link;
        public readonly int DefaultGroup;
        public Entry(string path, bool directory)
        {
            FullPath = path;
            Name = Path.GetFileName(path);
            string ext = Path.GetExtension(Name).ToLowerInvariant();
            Link = !directory && (ext == ".lnk" || ext == ".url");
            Label = Link ? Path.GetFileNameWithoutExtension(Name) : Name;
            DefaultGroup = Groups.Classify(Name, directory);
        }
    }

    internal static class Catalog
    {
        public static string Folder(bool shared)
        {
            return Environment.GetFolderPath(shared ? Environment.SpecialFolder.CommonDesktopDirectory :
                Environment.SpecialFolder.DesktopDirectory);
        }
    }
}

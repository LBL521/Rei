using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Shelf.Edge
{
    internal static class ExternalItems
    {
        static readonly HashSet<string> Documents = new HashSet<string>(
            (".doc .docx .ppt .pptx .xls .xlsx .pdf .epub .txt .rtf .md .wps .et .dps .csv .xmind " +
             ".mp3 .wav .flac .m4a .aac .png .jpg .gif .bmp .jpeg .webp .tiff .heic .avif " +
             ".mp4 .avi .mkv .webm .mov .wmv .zip .rar .7z").Split(' '),StringComparer.OrdinalIgnoreCase);

        // The extension is checked again before invoking the shell, independent
        // of the display label. Executables and scripts only support selection.
        internal static bool CanOpen(TileEntry item)
        {
            if (item == null || String.IsNullOrEmpty(item.Path)) return false;
            if (item.Folder) return true;
            string ext = Path.GetExtension(item.Path);
            return Documents.Contains(ext) || (item.Link &&
                (String.Equals(ext,".lnk",StringComparison.OrdinalIgnoreCase) ||
                 String.Equals(ext,".url",StringComparison.OrdinalIgnoreCase)));
        }

        // Called exclusively in response to an explicit open/reveal gesture.
        // Import and reload do not invoke shell handlers or inspect link targets.
        internal static void Open(TileEntry item, bool reveal)
        {
            if (item == null || !item.External || !Inventory.Available(item))
                throw new FileNotFoundException("入口已失效，文件可能已移走或暂时不可访问。");
            if (!reveal && CanOpen(item)) {
                using (Process.Start(new ProcessStartInfo(item.Path) {UseShellExecute=true})) { }
                return;
            }
            IntPtr pidl;
            Marshal.ThrowExceptionForHR(SHParseDisplayName(item.Path,IntPtr.Zero,out pidl,0,IntPtr.Zero));
            try {
                Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(pidl,0,IntPtr.Zero,0));
            } finally { Marshal.FreeCoTaskMem(pidl); }
        }

        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHParseDisplayName(string name,IntPtr context,out IntPtr item,uint mask,IntPtr attrs);

        [DllImport("shell32.dll",ExactSpelling=true)]
        static extern int SHOpenFolderAndSelectItems(IntPtr folder,uint count,IntPtr children,uint flags);
    }
}

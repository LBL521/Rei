using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
#if EDGE_NATIVE
using ImageSource=System.Drawing.Bitmap;
#else
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
#endif

namespace Shelf
{
    internal static class ShellItems
    {
#if EDGE_NATIVE
        // Use only the extension for links to files outside the desktop.
        public static ImageSource TypeIcon(string ext,bool folder)
        {
            ShellInfo info;
            if (SHGetFileInfo("item"+ext,folder?0x10u:0x80u,out info,
                (uint)Marshal.SizeOf(typeof(ShellInfo)),0x110)==IntPtr.Zero)return null;
            return CopyIcon(info.icon,48);
        }
#endif
        public static ImageSource Icon(string path, int pixels)
        {
            try
            {
                bool folder;
                path = DesktopItem(path, out folder);
                pixels = Math.Max(16, Math.Min(pixels, 256));
                string extension = folder ? "" : Path.GetExtension(path).ToLowerInvariant();

                // Extract only local icon resources. Never resolve or launch a shortcut.
                try
                {
                    ImageSource image = null;
                    if (extension == ".lnk")
                        image = ShortcutIcon(path, pixels);
                    else if (extension == ".url")
                    {
                        var file = new StringBuilder(2048);
                        GetPrivateProfileString("InternetShortcut", "IconFile", "", file, file.Capacity, path);
                        int index = GetPrivateProfileInt("InternetShortcut", "IconIndex", 0, path);
                        image = ResourceIcon(file.ToString(), index, pixels);
                    }
                    else if (extension == ".exe" || extension == ".ico")
                        image = ResourceIcon(path, 0, pixels);
                    if (image != null) return image;
                }
                catch (Exception) { /* Broken or remote links use the generic icon below. */ }

                // SHGFI_ICON | SHGFI_USEFILEATTRIBUTES uses the type association, not the document.
                ShellInfo info;
                if (SHGetFileInfo("item" + extension, folder ? 0x10u : 0x80u, out info,
                    (uint)Marshal.SizeOf(typeof(ShellInfo)), 0x110) == IntPtr.Zero) return null;
                return CopyIcon(info.icon, pixels);
            }
            catch (Exception) { return null; }
        }

        public static void Open(string path)
        {
            bool folder;
            path = DesktopItem(path, out folder);
            using (Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })) { }
        }

        public static void Reveal(string path)
        {
            bool folder;
            path = DesktopItem(path, out folder);
            IntPtr item;
            Marshal.ThrowExceptionForHR(SHParseDisplayName(path, IntPtr.Zero, out item, 0, IntPtr.Zero));
            try { Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(item, 0, IntPtr.Zero, 0)); }
            finally { Marshal.FreeCoTaskMem(item); }
        }

        static string DesktopItem(string path, out bool folder)
        {
            path = FullLocalPath(path);
            string parent = Path.GetDirectoryName(path);
            if (!String.Equals(parent, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), StringComparison.OrdinalIgnoreCase)
                && !String.Equals(parent, Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("只能打开桌面上的项目。");
            var attr = LocalAttributes(path);
            if ((attr & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                throw new UnauthorizedAccessException("这个项目已隐藏。");
            folder = (attr & FileAttributes.Directory) != 0;
            return path;
        }

        static string FullLocalPath(string path)
        {
            if (String.IsNullOrEmpty(path) || path.Length < 3 || path[1] != ':' || path[2] != '\\'
                || path.IndexOf(':', 2) >= 0)
                throw new UnauthorizedAccessException("只支持本机路径。");
            return Path.GetFullPath(path);
        }

        static FileAttributes LocalAttributes(string path)
        {
            var type = new DriveInfo(Path.GetPathRoot(path)).DriveType;
            if (type != DriveType.Fixed && type != DriveType.Removable)
                throw new UnauthorizedAccessException("只支持本机磁盘。");
            // Check each component before following it, including junctions to other volumes.
            int end = 2;
            do
            {
                end = path.IndexOf('\\', end + 1);
                var attr = File.GetAttributes(end < 0 ? path : path.Substring(0, end));
                if ((attr & FileAttributes.ReparsePoint) != 0)
                    throw new UnauthorizedAccessException("请从资源管理器中打开此链接。");
                if (end < 0) return attr;
            } while (true);
        }

        static ImageSource ShortcutIcon(string path, int pixels)
        {
            var link = (IShellLinkW)Activator.CreateInstance(Type.GetTypeFromCLSID(
                new Guid("00021401-0000-0000-C000-000000000046")));
            try
            {
                ((IPersistFile)link).Load(path, 0);
                var file = new StringBuilder(2048);
                int index;
                if (link.GetIconLocation(file, file.Capacity, out index) == 0 && file.Length != 0)
                {
                    var icon = ResourceIcon(file.ToString(), index, pixels);
                    if (icon != null) return icon;
                }
                file.Clear();
                // SLGP_RAWPATH obtains the stored target without searching for moved files.
                return link.GetPath(file, file.Capacity, IntPtr.Zero, 4) == 0
                    ? ResourceIcon(file.ToString(), 0, pixels) : null;
            }
            finally { Marshal.FinalReleaseComObject(link); }
        }

        static ImageSource ResourceIcon(string file, int index, int pixels)
        {
            if (String.IsNullOrWhiteSpace(file)) return null;
            file = FullLocalPath(Environment.ExpandEnvironmentVariables(file.Trim().Trim('"')));
            switch (Path.GetExtension(file).ToLowerInvariant())
            {
                case ".exe": case ".ico": case ".dll": case ".icl": case ".mun": break;
                default: return null;
            }
            if ((LocalAttributes(file) & (FileAttributes.Directory | FileAttributes.Offline)) != 0) return null;
            IntPtr icon;
            return PrivateExtractIcons(file, index, pixels, pixels, out icon, IntPtr.Zero, 1, 0) == 1
                ? CopyIcon(icon, pixels) : null;
        }

        static ImageSource CopyIcon(IntPtr icon, int pixels)
        {
            if (icon == IntPtr.Zero) return null;
            try
            {
#if EDGE_NATIVE
                using(var borrowed=System.Drawing.Icon.FromHandle(icon))return borrowed.ToBitmap();
#else
                var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty,
                    BitmapSizeOptions.FromWidthAndHeight(pixels, pixels));
                image.Freeze();
                return image;
#endif
            }
            finally { DestroyIcon(icon); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ShellInfo
        {
            public IntPtr icon;
            public int index;
            public uint attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string displayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string typeName;
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file,
                int size, IntPtr data, uint flags);
            // Unused COM vtable slots preceding GetIconLocation.
            void GetIDList(); void SetIDList(); void GetDescription(); void SetDescription();
            void GetWorkingDirectory(); void SetWorkingDirectory(); void GetArguments(); void SetArguments();
            void GetHotkey(); void SetHotkey(); void GetShowCmd(); void SetShowCmd();
            [PreserveSig] int GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file,
                int size, out int index);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path, uint attr, out ShellInfo info, uint size, uint flags);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int SHParseDisplayName(string path, IntPtr context, out IntPtr item, uint flags, IntPtr attr);
        [DllImport("shell32.dll")]
        static extern int SHOpenFolderAndSelectItems(IntPtr folder, uint count, IntPtr children, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file, int index, int width, int height, out IntPtr icon,
            IntPtr ids, uint count, uint flags);
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetPrivateProfileString(string section, string key, string fallback,
            StringBuilder value, int size, string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int GetPrivateProfileInt(string section, string key, int fallback, string path);
    }
}

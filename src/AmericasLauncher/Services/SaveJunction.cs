// SPDX-License-Identifier: GPL-2.0-only
using System.ComponentModel;
using System.IO;
using System.Text;
using Windows.Win32;
using Windows.Win32.Storage.FileSystem;

namespace AmericasLauncher.Services;

/// <summary>Build a directory junction next to the saves folder before moving any player files.
/// A local junction works without admin rights or Developer Mode.</summary>
internal static class SaveJunction
{
    internal static bool PointsTo(string folder, string target) =>
        new DirectoryInfo(folder).LinkTarget is { } link && Path.IsPathFullyQualified(link)
        && string.Equals(Path.TrimEndingDirectorySeparator(link), target, StringComparison.OrdinalIgnoreCase);

    internal static unsafe void Create(string folder, string target)
    {
        // The mount-point reparse buffer stores two UTF-16 names. Its offsets and lengths are in bytes,
        // relative to the first name. Neither length includes the terminating null.
        var substitute = Encoding.Unicode.GetBytes(@"\??\" + target);
        var display = Encoding.Unicode.GetBytes(target);
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(PInvoke.IO_REPARSE_TAG_MOUNT_POINT);
        writer.Write(checked((ushort)(12 + substitute.Length + display.Length)));
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write((ushort)substitute.Length);
        writer.Write((ushort)(substitute.Length + 2));
        writer.Write((ushort)display.Length);
        writer.Write(substitute);
        writer.Write((ushort)0);
        writer.Write(display);
        writer.Write((ushort)0);

        Directory.CreateDirectory(folder);
        using var handle = PInvoke.CreateFile(folder, (uint)FILE_ACCESS_RIGHTS.FILE_GENERIC_WRITE,
            FILE_SHARE_MODE.FILE_SHARE_NONE, null, FILE_CREATION_DISPOSITION.OPEN_EXISTING,
            FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT, null);
        if (handle.IsInvalid || !PInvoke.DeviceIoControl(handle, PInvoke.FSCTL_SET_REPARSE_POINT, buffer.ToArray(), default, out _, null))
            throw new IOException("Could not create a junction at " + folder + ". " + new Win32Exception().Message);
    }
}

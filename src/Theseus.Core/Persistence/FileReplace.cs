using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using Theseus.Core.Diagnostics;

namespace Theseus.Core.Persistence;

/// <summary>
/// Puts one file in another's place in a single step, while the other may be open for reading.
///
/// An ordinary Windows rename is refused for as long as any handle is open on the destination,
/// whatever sharing that handle allows, so a file that is read often can never be replaced that
/// way: measured here, six readers in a loop starved a replace through eight attempts. A rename
/// with POSIX semantics succeeds while readers that share delete access hold the old file, which
/// they go on reading to its end; a path is never missing and never half written.
///
/// A file can also be held in a way no share mode shows: a handle the file system does not check
/// sharing against, such as an anti-virus or endpoint filter's, refuses every replace of the file
/// (with or without POSIX semantics) for as long as it is held, measured here at over half an hour,
/// though the file opens with no sharing at all and can be renamed and deleted. Such a handle only
/// refuses taking away the file's last name, so the file is given a second name first.
/// </summary>
internal static class FileReplace
{
    /// <summary>Six attempts, about 150 ms in all, then the last refusal is thrown as it is.</summary>
    private static readonly int[] RetryDelaysMilliseconds = [5, 10, 20, 40, 75];

    public static void Move(string source, string destination)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                MoveOnce(source, destination);

                return;
            }
            catch (Exception exception) when (
                attempt < RetryDelaysMilliseconds.Length && exception is IOException or UnauthorizedAccessException)
            {
                // A handle opened without delete sharing, or a scanner on the new file, goes in moments.
                Thread.Sleep(RetryDelaysMilliseconds[attempt]);
            }
        }
    }

    private static void MoveOnce(string source, string destination)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.Move(source, destination, overwrite: true);

            return;
        }

        try
        {
            Rename(source, destination);
        }
        catch (UnauthorizedAccessException)
        {
            string spare = $"{destination}.{Guid.NewGuid():N}.held";

            if (!CanBeDeleted(destination) || !CreateHardLinkW(spare, destination, IntPtr.Zero))
            {
                throw;
            }

            try
            {
                Rename(source, destination);
            }
            catch
            {
                RemoveSpare(spare);

                throw;
            }

            RemoveSpare(spare);
        }
    }

    /// <summary>The write has already succeeded or failed on its own account; a spare name the holder still pins is only reported.</summary>
    private static void RemoveSpare(string spare)
    {
        try
        {
            File.Delete(spare);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Warning(exception, "Left {Path}, a second name for a replaced file something still holds", spare);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void Rename(string source, string destination)
    {
        if (!TryPosixRename(source, destination))
        {
            File.Move(source, destination, overwrite: true);
        }
    }

    /// <summary>False while any handle that withholds delete sharing is open on the file: that refusal is real.</summary>
    [SupportedOSPlatform("windows")]
    private static bool CanBeDeleted(string path)
    {
        const uint DeleteAccess = 0x00010000;

        using SafeFileHandle handle = CreateFileW(path, DeleteAccess,
            FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);

        return !handle.IsInvalid;
    }

    /// <returns>False when the file system does not offer the rename, so the caller uses the ordinary one.</returns>
    [SupportedOSPlatform("windows")]
    private static bool TryPosixRename(string source, string destination)
    {
        const uint DeleteAccess = 0x00010000;
        const uint Synchronize = 0x00100000;
        const int FileRenameInfoEx = 22;
        const uint ReplaceIfExists = 0x1;
        const uint PosixSemantics = 0x2;

        using SafeFileHandle handle = CreateFileW(source, DeleteAccess | Synchronize,
            FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);

        if (handle.IsInvalid)
        {
            throw Failure(Marshal.GetLastPInvokeError(), source);
        }

        // FILE_RENAME_INFO: flags, root directory handle, name length in bytes, then the name.
        string target = Path.GetFullPath(destination);
        int nameBytes = target.Length * sizeof(char);
        int nameOffset = (2 * IntPtr.Size) + sizeof(int);
        int size = nameOffset + nameBytes + sizeof(char);
        IntPtr buffer = Marshal.AllocHGlobal(size);

        try
        {
            for (int offset = 0; offset < size; offset++)
            {
                Marshal.WriteByte(buffer, offset, 0);
            }

            Marshal.WriteInt32(buffer, 0, (int)(ReplaceIfExists | PosixSemantics));
            Marshal.WriteInt32(buffer, 2 * IntPtr.Size, nameBytes);
            Marshal.Copy(target.ToCharArray(), 0, buffer + nameOffset, target.Length);

            if (SetFileInformationByHandle(handle, FileRenameInfoEx, buffer, (uint)size))
            {
                return true;
            }

            int error = Marshal.GetLastPInvokeError();

            // Invalid function, not supported, invalid parameter: FAT, some network shares, older Windows.
            if (error is 1 or 50 or 87)
            {
                return false;
            }

            throw Failure(error, destination);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static Exception Failure(int error, string path)
    {
        string message = $"{new Win32Exception(error).Message} : '{path}'";

        return error is 5
            ? new UnauthorizedAccessException(message)
            : error is 2 or 3
                ? new FileNotFoundException(message, path)
                : new IOException(message, unchecked((int)0x80070000) | error);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(
        string fileName, uint desiredAccess, FileShare shareMode, IntPtr securityAttributes,
        FileMode creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string fileName, string existingFileName, IntPtr securityAttributes);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(
        SafeFileHandle file, int fileInformationClass, IntPtr fileInformation, uint bufferSize);
}

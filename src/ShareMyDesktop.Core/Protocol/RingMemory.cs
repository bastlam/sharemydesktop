using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace ShareMyDesktop.Core.Protocol;

// Zone mémoire qui porte l'anneau : objet nommé partagé en production,
// simple tampon non managé dans les tests (pas d'objet nommé).
public unsafe interface IRingMemory : IDisposable
{
    byte* Base { get; }

    long Size { get; }

    // Vrai si l'objet existait déjà à l'ouverture (un filtre le gardait ouvert).
    bool Existed { get; }
}

// Tampon non managé de la taille du contrat, mis à zéro. Sert aux tests et aux outils.
public sealed unsafe class UnmanagedRingMemory : IRingMemory
{
    private byte* _base;

    public UnmanagedRingMemory(long size = FrameRingLayout.TotalSize, bool existed = false)
    {
        _base = (byte*)NativeMemory.AllocZeroed((nuint)size);
        Size = size;
        Existed = existed;
    }

    public byte* Base => _base;

    public long Size { get; }

    public bool Existed { get; }

    public void Dispose()
    {
        if (_base != null)
        {
            NativeMemory.Free(_base);
            _base = null;
        }
    }
}

// Objet de mémoire partagée nommé « Local\ShareMyDesktop.Frames.v1 », créé avec un
// descripteur de sécurité explicite : seul l'utilisateur courant et SYSTEM y ont accès.
public sealed unsafe partial class SharedRingMemory : IRingMemory
{
    private const uint PageReadWrite = 0x04;
    private const uint FileMapRead = 0x0004;
    private const uint FileMapWrite = 0x0002;
    private const int ErrorAlreadyExists = 183;
    private const uint SddlRevision1 = 1;

    private nint _mapping;
    private byte* _view;

    private SharedRingMemory(nint mapping, byte* view, long size, bool existed)
    {
        _mapping = mapping;
        _view = view;
        Size = size;
        Existed = existed;
    }

    public byte* Base => _view;

    public long Size { get; }

    public bool Existed { get; }

    // SDDL du contrat : accès complet à l'utilisateur et à SYSTEM, rien pour les autres.
    public static string BuildSddl()
    {
        using var identity = WindowsIdentity.GetCurrent();
        string sid = identity.User?.Value ?? throw new InvalidOperationException("Current user SID unavailable.");
        return $"D:P(A;;GA;;;{sid})(A;;GA;;;SY)";
    }

    // Ouvre l'objet s'il existe, sinon le crée (taille fixe du contrat).
    public static SharedRingMemory CreateOrOpen(string name = FrameRingLayout.SharedName, long size = FrameRingLayout.TotalSize)
    {
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(BuildSddl(), SddlRevision1, out nint descriptor, out _))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "ConvertStringSecurityDescriptorToSecurityDescriptor failed");
        }

        try
        {
            var attributes = new SecurityAttributes
            {
                Length = (uint)sizeof(SecurityAttributes),
                SecurityDescriptor = descriptor,
                InheritHandle = 0,
            };

            nint mapping = CreateFileMappingW(
                new nint(-1), ref attributes, PageReadWrite, (uint)(size >> 32), (uint)(size & 0xFFFFFFFF), name);
            int error = Marshal.GetLastPInvokeError();
            if (mapping == 0)
            {
                throw new Win32Exception(error, "CreateFileMapping failed");
            }

            bool existed = error == ErrorAlreadyExists;
            byte* view = (byte*)MapViewOfFile(mapping, FileMapRead | FileMapWrite, 0, 0, 0);
            if (view == null)
            {
                int mapError = Marshal.GetLastPInvokeError();
                CloseHandle(mapping);
                throw new Win32Exception(mapError, "MapViewOfFile failed");
            }

            // Un objet existant peut avoir été créé avec une autre taille : on le vérifie.
            MemoryBasicInformation info = default;
            if (VirtualQuery(view, out info, (nuint)sizeof(MemoryBasicInformation)) == 0
                || (long)info.RegionSize < size)
            {
                UnmapViewOfFile(view);
                CloseHandle(mapping);
                throw new InvalidOperationException("Existing shared memory object is smaller than the protocol size.");
            }

            return new SharedRingMemory(mapping, view, size, existed);
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    public void Dispose()
    {
        if (_view != null)
        {
            UnmapViewOfFile(_view);
            _view = null;
        }

        if (_mapping != 0)
        {
            CloseHandle(_mapping);
            _mapping = 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public uint Length;
        public nint SecurityDescriptor;
        public int InheritHandle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public nint BaseAddress;
        public nint AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public nuint RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateFileMappingW(nint file, ref SecurityAttributes attributes, uint protect, uint maxSizeHigh, uint maxSizeLow, string name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial void* MapViewOfFile(nint mapping, uint access, uint offsetHigh, uint offsetLow, nuint bytes);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnmapViewOfFile(void* address);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("kernel32.dll")]
    private static partial nuint VirtualQuery(void* address, out MemoryBasicInformation info, nuint length);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, uint revision, out nint descriptor, out uint size);
}

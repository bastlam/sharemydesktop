using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Foundation;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using WinRT;

namespace ShareMyDesktop.Core.Sources;

// Ponts entre Direct3D 11 (Vortice) et les objets WinRT de Windows.Graphics.Capture.
// Les interfaces d'interopérabilité sont appelées directement par leur table virtuelle.
internal static unsafe partial class WinRtInterop
{
    private static readonly Guid IidGraphicsCaptureItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    private static readonly Guid IidGraphicsCaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid IidDxgiInterfaceAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
    private static readonly Guid IidId3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    // GraphicsCaptureItem pour un moniteur entier (IGraphicsCaptureItemInterop::CreateForMonitor).
    public static GraphicsCaptureItem CreateItemForMonitor(nint monitor)
    {
        const string className = "Windows.Graphics.Capture.GraphicsCaptureItem";
        Marshal.ThrowExceptionForHR(WindowsCreateString(className, (uint)className.Length, out nint hstring));
        nint factory = 0;
        try
        {
            Guid iid = IidGraphicsCaptureItemInterop;
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(hstring, ref iid, out factory));
            nint* vtable = *(nint**)factory;
            // Ordre de la table : IUnknown (3), CreateForWindow (3), CreateForMonitor (4).
            var createForMonitor = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)vtable[4];
            Guid itemIid = IidGraphicsCaptureItem;
            nint itemPtr = 0;
            Marshal.ThrowExceptionForHR(createForMonitor(factory, monitor, &itemIid, &itemPtr));
            try
            {
                return GraphicsCaptureItem.FromAbi(itemPtr);
            }
            finally
            {
                Marshal.Release(itemPtr);
            }
        }
        finally
        {
            if (factory != 0)
            {
                Marshal.Release(factory);
            }

            _ = WindowsDeleteString(hstring);
        }
    }

    // IDirect3DDevice WinRT à partir de l'appareil DXGI (CreateDirect3D11DeviceFromDXGIDevice).
    public static IDirect3DDevice CreateDirect3DDevice(nint dxgiDevice)
    {
        Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice, out nint inspectable));
        try
        {
            return MarshalInterface<IDirect3DDevice>.FromAbi(inspectable);
        }
        finally
        {
            Marshal.Release(inspectable);
        }
    }

    // Pointeur ID3D11Texture2D (référence ajoutée) d'une surface WinRT (IDirect3DDxgiInterfaceAccess::GetInterface).
    public static nint GetTexturePointer(IDirect3DSurface surface)
    {
        nint surfacePtr = MarshalInterface<IDirect3DSurface>.FromManaged(surface);
        nint access = 0;
        try
        {
            Guid iidAccess = IidDxgiInterfaceAccess;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(surfacePtr, in iidAccess, out access));
            nint* vtable = *(nint**)access;
            var getInterface = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)vtable[3];
            Guid iidTexture = IidId3D11Texture2D;
            nint texture = 0;
            Marshal.ThrowExceptionForHR(getInterface(access, &iidTexture, &texture));
            return texture;
        }
        finally
        {
            if (access != 0)
            {
                Marshal.Release(access);
            }

            Marshal.Release(surfacePtr);
        }
    }

    // IMemoryBufferByteAccess (accès aux octets d'un SoftwareBitmap verrouillé).
    private static readonly Guid IidMemoryBufferByteAccess = new("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D");

    // Copie une image NV12 en plans contigus (Y : largeur × hauteur, puis UV entrelacé :
    // largeur × hauteur / 2), quel que soit le pas de ligne de chaque plan.
    public static void CopyNv12(SoftwareBitmap bitmap, byte[] destination)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ArgumentNullException.ThrowIfNull(destination);
        int width = bitmap.PixelWidth;
        int height = bitmap.PixelHeight;
        if (destination.Length < width * height * 3 / 2)
        {
            throw new ArgumentException("Destination buffer too small.", nameof(destination));
        }

        using BitmapBuffer buffer = bitmap.LockBuffer(BitmapBufferAccessMode.Read);
        BitmapPlaneDescription luma = buffer.GetPlaneDescription(0);
        BitmapPlaneDescription chroma = buffer.GetPlaneDescription(1);
        WithBytes(buffer, (data, capacity) =>
        {
            fixed (byte* dst = destination)
            {
                CopyRows(data, capacity, luma.StartIndex, luma.Stride, width, height, dst);
                CopyRows(data, capacity, chroma.StartIndex, chroma.Stride, width, height / 2, dst + ((long)width * height));
            }
        });
    }

    // Copie une image BGRA 8 bits en lignes contiguës de haut en bas (largeur × 4 octets par
    // ligne). Gère un pas de ligne quelconque, y compris négatif (image rangée de bas en haut),
    // que SoftwareBitmap.CopyToBuffer refuse.
    public static void CopyBgra(SoftwareBitmap bitmap, byte[] destination)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ArgumentNullException.ThrowIfNull(destination);
        int width = bitmap.PixelWidth;
        int height = bitmap.PixelHeight;
        if (destination.Length < width * 4 * height)
        {
            throw new ArgumentException("Destination buffer too small.", nameof(destination));
        }

        using BitmapBuffer buffer = bitmap.LockBuffer(BitmapBufferAccessMode.Read);
        BitmapPlaneDescription plane = buffer.GetPlaneDescription(0);
        WithBytes(buffer, (data, capacity) =>
        {
            fixed (byte* dst = destination)
            {
                CopyRows(data, capacity, plane.StartIndex, plane.Stride, width * 4, height, dst);
            }
        });
    }

    private delegate void BytesAction(byte* data, uint capacity);

    // Accès aux octets d'un tampon verrouillé (IMemoryBufferByteAccess::GetBuffer).
    private static void WithBytes(BitmapBuffer buffer, BytesAction action)
    {
        using IMemoryBufferReference reference = buffer.CreateReference();
        nint referencePtr = MarshalInterface<IMemoryBufferReference>.FromManaged(reference);
        nint access = 0;
        try
        {
            Guid iid = IidMemoryBufferByteAccess;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(referencePtr, in iid, out access));
            nint* vtable = *(nint**)access;
            var getBuffer = (delegate* unmanaged[Stdcall]<nint, byte**, uint*, int>)vtable[3];
            byte* data;
            uint capacity;
            Marshal.ThrowExceptionForHR(getBuffer(access, &data, &capacity));
            action(data, capacity);
        }
        finally
        {
            if (access != 0)
            {
                Marshal.Release(access);
            }

            Marshal.Release(referencePtr);
        }
    }

    // Copie rows lignes de rowBytes octets vers dst (lignes contiguës, de haut en bas). Pas
    // négatif : StartIndex désigne en principe la ligne du haut et les lignes remontent ; sinon
    // (StartIndex au début du tampon), elles sont rangées de bas en haut.
    private static void CopyRows(byte* data, uint capacity, long start, long stride, int rowBytes, int rows, byte* dst)
    {
        bool bottomUpFromStart = stride < 0 && start + ((rows - 1) * stride) < 0;
        long absStride = Math.Abs(stride);
        for (int y = 0; y < rows; y++)
        {
            long offset = bottomUpFromStart ? start + ((rows - 1 - y) * absStride) : start + (y * stride);
            if (offset < 0 || offset + rowBytes > capacity)
            {
                throw new InvalidOperationException("Frame layout is outside its buffer.");
            }

            Buffer.MemoryCopy(data + offset, dst + ((long)y * rowBytes), rowBytes, rowBytes);
        }
    }

    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string source, uint length, out nint hstring);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint hstring);

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(nint activatableClassId, ref Guid iid, out nint factory);

    [LibraryImport("d3d11.dll")]
    private static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);
}

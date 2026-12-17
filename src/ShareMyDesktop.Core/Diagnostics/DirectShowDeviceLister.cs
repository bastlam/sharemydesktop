using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace ShareMyDesktop.Core.Diagnostics;

// Caméra vue par les applications DirectShow (Teams, navigateurs).
// DevicePath non nul : webcam matérielle (pilote KS) ; sinon filtre logiciel (ShareMyDesktop, OBS…).
public sealed record DirectShowCamera(string Name, string? DevicePath, string? Clsid)
{
    public bool IsHardware => !string.IsNullOrEmpty(DevicePath);

    public bool IsShareMyDesktop => string.Equals(Clsid, FilterRegistrationProbe.FilterClsid, StringComparison.OrdinalIgnoreCase);

    // Ligne du diagnostic et de l'écran « État ».
    public override string ToString() => IsHardware ? $"{Name} (webcam)" : $"{Name} (filtre logiciel {Clsid ?? "?"})";
}

// Énumération des caméras DirectShow par ICreateDevEnum, comme le font les applications
// (catégorie CLSID_VideoInputDeviceCategory) : webcams matérielles et filtres logiciels.
// Aucun filtre n'est instancié : seules les propriétés des monikers sont lues.
public static class DirectShowDeviceLister
{
    private static readonly Guid ClsidSystemDeviceEnum = new("62BE5D10-60EB-11D0-BD3B-00A0C911CE86");
    private static readonly Guid ClsidVideoInputDeviceCategory = new("860BB310-5D01-11D0-BD3B-00A0C911CE86");
    private static readonly Guid IidPropertyBag = new("55272A00-42CB-11CE-8135-00AA004BB851");

    // S_FALSE de CreateClassEnumerator : catégorie vide (aucune caméra).
    private const int SFalse = 1;

    public static IReadOnlyList<DirectShowCamera> GetCameras()
    {
        var cameras = new List<DirectShowCamera>();
        Type? type = Type.GetTypeFromCLSID(ClsidSystemDeviceEnum, throwOnError: false);
        if (type is null || Activator.CreateInstance(type) is not ICreateDevEnum devEnum)
        {
            return cameras;
        }

        IEnumMoniker? enumMoniker = null;
        try
        {
            Guid category = ClsidVideoInputDeviceCategory;
            int hr = devEnum.CreateClassEnumerator(ref category, out enumMoniker, 0);
            if (hr == SFalse || hr < 0 || enumMoniker is null)
            {
                return cameras;
            }

            var monikers = new IMoniker[1];
            while (enumMoniker.Next(1, monikers, 0) == 0)
            {
                IMoniker moniker = monikers[0];
                try
                {
                    if (ReadCamera(moniker) is { } camera)
                    {
                        cameras.Add(camera);
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(moniker);
                }
            }
        }
        finally
        {
            if (enumMoniker is not null)
            {
                Marshal.ReleaseComObject(enumMoniker);
            }

            Marshal.ReleaseComObject(devEnum);
        }

        return cameras;
    }

    // Lit FriendlyName, DevicePath et CLSID dans le sac de propriétés du moniker.
    private static DirectShowCamera? ReadCamera(IMoniker moniker)
    {
        Guid iid = IidPropertyBag;
        moniker.BindToStorage(null!, null, ref iid, out object bagObject);
        if (bagObject is not IPropertyBag bag)
        {
            return null;
        }

        try
        {
            string? name = ReadString(bag, "FriendlyName");
            return name is null ? null : new DirectShowCamera(name, ReadString(bag, "DevicePath"), ReadString(bag, "CLSID"));
        }
        finally
        {
            Marshal.ReleaseComObject(bag);
        }
    }

    private static string? ReadString(IPropertyBag bag, string property) =>
        bag.Read(property, out object? value, 0) >= 0 ? value as string : null;

    [ComImport]
    [Guid("29840822-5B84-11D0-BD3B-00A0C911CE86")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICreateDevEnum
    {
        [PreserveSig]
        int CreateClassEnumerator(ref Guid clsidDeviceClass, out IEnumMoniker? enumMoniker, int flags);
    }

    [ComImport]
    [Guid("55272A00-42CB-11CE-8135-00AA004BB851")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyBag
    {
        [PreserveSig]
        int Read([MarshalAs(UnmanagedType.LPWStr)] string propertyName, [MarshalAs(UnmanagedType.Struct)] out object? value, nint errorLog);

        [PreserveSig]
        int Write([MarshalAs(UnmanagedType.LPWStr)] string propertyName, [MarshalAs(UnmanagedType.Struct)] ref object value);
    }
}

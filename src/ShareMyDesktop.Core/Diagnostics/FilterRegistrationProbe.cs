using System.Diagnostics;
using Microsoft.Win32;

namespace ShareMyDesktop.Core.Diagnostics;

// Résultat de la vérification de l'enregistrement du filtre caméra.
public sealed record FilterRegistration(bool ClsidRegistered, string? DllPath, bool DllExists, string? DllVersion, bool InVideoCategory)
{
    public bool IsHealthy => ClsidRegistered && DllExists && InVideoCategory;
}

// Lecture du registre : clé du CLSID dans HKLM (chemin, existence et version de la DLL) et
// inscription dans la catégorie des périphériques d'entrée vidéo (vue des applications DirectShow).
public static class FilterRegistrationProbe
{
    // Identité fixe du filtre (src/ShareMyDesktop.Camera/CameraIds.h) : ne jamais changer.
    public const string FilterClsid = "{51D472D9-7758-4006-A84B-009B93F991CB}";
    public const string FilterName = "ShareMyDesktop";

    // CLSID_VideoInputDeviceCategory.
    private const string VideoInputCategory = "{860BB310-5D01-11D0-BD3B-00A0C911CE86}";

    public static FilterRegistration Probe()
    {
        string? dllPath = null;
        bool clsid = false;
        using (RegistryKey? key = Registry.ClassesRoot.OpenSubKey($@"CLSID\{FilterClsid}\InprocServer32"))
        {
            if (key is not null)
            {
                clsid = true;
                dllPath = key.GetValue(null) as string;
            }
        }

        bool exists = dllPath is not null && File.Exists(dllPath);
        string? version = exists ? FileVersionInfo.GetVersionInfo(dllPath!).FileVersion : null;

        return new FilterRegistration(clsid, dllPath, exists, version, IsInVideoCategory());
    }

    // IFilterMapper2::RegisterFilter nomme la clé d'instance d'après le nom d'instance
    // (« ShareMyDesktop »), pas d'après le CLSID : on cherche une instance dont la valeur
    // CLSID est celle du filtre.
    private static bool IsInVideoCategory()
    {
        using RegistryKey? instances = Registry.ClassesRoot.OpenSubKey($@"CLSID\{VideoInputCategory}\Instance");
        if (instances is null)
        {
            return false;
        }

        foreach (string sub in instances.GetSubKeyNames())
        {
            using RegistryKey? entry = instances.OpenSubKey(sub);
            if (entry?.GetValue("CLSID") is string value && string.Equals(value, FilterClsid, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // Caméras vues par les applications DirectShow, par ICreateDevEnum (webcams matérielles
    // comprises). En cas d'échec de l'interop COM, repli sur la lecture du registre (filtres
    // logiciels seulement).
    public static IReadOnlyList<string> ListDirectShowCameras()
    {
        try
        {
            return DirectShowDeviceLister.GetCameras().Select(c => c.ToString()).ToList();
        }
#pragma warning disable CA1031 // Le diagnostic ne doit jamais échouer pour cette liste.
        catch (Exception)
#pragma warning restore CA1031
        {
            return ListRegisteredFilters();
        }
    }

    // Filtres logiciels inscrits dans la catégorie des entrées vidéo du registre.
    private static List<string> ListRegisteredFilters()
    {
        var names = new List<string>();
        using RegistryKey? instances = Registry.ClassesRoot.OpenSubKey($@"CLSID\{VideoInputCategory}\Instance");
        if (instances is null)
        {
            return names;
        }

        foreach (string sub in instances.GetSubKeyNames())
        {
            using RegistryKey? entry = instances.OpenSubKey(sub);
            if (entry?.GetValue("FriendlyName") is string name)
            {
                names.Add(name);
            }
        }

        return names;
    }
}

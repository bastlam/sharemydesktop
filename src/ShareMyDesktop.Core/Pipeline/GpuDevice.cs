using SharpGen.Runtime;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace ShareMyDesktop.Core.Pipeline;

// Appareil Direct3D 11 avec support BGRA et vidéo, créé sur l'adaptateur qui affiche
// le moniteur capturé (sinon l'adaptateur par défaut). Le contexte immédiat est protégé
// pour le multi-fil : le gestionnaire FrameArrived ne fait qu'une copie de texture.
public sealed class GpuDevice : IDisposable
{
    private GpuDevice(ID3D11Device device, ID3D11DeviceContext context, string adapterName)
    {
        Device = device;
        Context = context;
        AdapterName = adapterName;
        using ID3D11Multithread multithread = context.QueryInterface<ID3D11Multithread>();
        multithread.SetMultithreadProtected(true);
    }

    public ID3D11Device Device { get; }

    public ID3D11DeviceContext Context { get; }

    public string AdapterName { get; }

    public static GpuDevice CreateForMonitor(nint monitor)
    {
        using IDXGIFactory1 factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        IDXGIAdapter1? chosen = null;
        for (uint i = 0; factory.EnumAdapters1(i, out IDXGIAdapter1? adapter).Success; i++)
        {
            if (chosen is null && AdapterHasMonitor(adapter!, monitor))
            {
                chosen = adapter;
            }
            else
            {
                adapter!.Dispose();
            }
        }

        try
        {
            FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0];
            DeviceCreationFlags flags = DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport;
            Result result = D3D11.D3D11CreateDevice(
                chosen,
                chosen is null ? DriverType.Hardware : DriverType.Unknown,
                flags,
                levels,
                out ID3D11Device? device,
                out ID3D11DeviceContext? context);
            if (result.Failure || device is null || context is null)
            {
                // Sans support vidéo (pilote ancien) : repli BGRA seul ; GpuScaler passe alors par le processeur.
                result = D3D11.D3D11CreateDevice(
                    chosen,
                    chosen is null ? DriverType.Hardware : DriverType.Unknown,
                    DeviceCreationFlags.BgraSupport,
                    levels,
                    out device,
                    out context);
                result.CheckError();
            }

            string name = chosen?.Description1.Description ?? "default adapter";
            return new GpuDevice(device!, context!, name);
        }
        finally
        {
            chosen?.Dispose();
        }
    }

    private static bool AdapterHasMonitor(IDXGIAdapter1 adapter, nint monitor)
    {
        for (uint j = 0; adapter.EnumOutputs(j, out IDXGIOutput? output).Success; j++)
        {
            using (output)
            {
                if (output!.Description.Monitor == monitor)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Vrai si le code d'erreur signale la perte de l'appareil (pilote mis à jour, carte changée).
    public static bool IsDeviceLost(Exception exception) =>
        exception is SharpGenException sge
        && (sge.ResultCode == Vortice.DXGI.ResultCode.DeviceRemoved
            || sge.ResultCode == Vortice.DXGI.ResultCode.DeviceReset
            || sge.ResultCode == Vortice.DXGI.ResultCode.DeviceHung);

    public void Dispose()
    {
        Context.ClearState();
        Context.Dispose();
        Device.Dispose();
    }
}

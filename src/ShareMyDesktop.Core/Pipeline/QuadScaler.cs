using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace ShareMyDesktop.Core.Pipeline;

// Repli GPU quand le processeur vidéo Direct3D 11 est absent ou refuse le format : copie de
// la capture dans une texture avec sa chaîne de mipmaps (GenerateMips), puis dessin d'un
// triangle plein écran dans le rectangle de LetterboxCalculator, filtrage trilinéaire (une
// réduction forte reste lisible, sans scintillement). Fond noir, jamais de rognage.
internal sealed class QuadScaler : IDisposable
{
    // Triangle plein écran généré depuis SV_VertexID (aucun tampon de sommets).
    private const string ShaderSource = """
        Texture2D source : register(t0);
        SamplerState trilinear : register(s0);

        struct VsOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };

        VsOut vs_main(uint id : SV_VertexID)
        {
            VsOut o;
            o.uv = float2((id << 1) & 2, id & 2);
            o.pos = float4(o.uv * float2(2, -2) + float2(-1, 1), 0, 1);
            return o;
        }

        float4 ps_main(VsOut i) : SV_Target
        {
            return float4(source.Sample(trilinear, i.uv).rgb, 1);
        }
        """;

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11VertexShader _vertexShader;
    private readonly ID3D11PixelShader _pixelShader;
    private readonly ID3D11SamplerState _sampler;
    private readonly ID3D11RenderTargetView _outputView;
    private ID3D11Texture2D? _mipTexture;
    private ID3D11ShaderResourceView? _mipView;
    private int _width;
    private int _height;
    private PixelRect _dest;

    // output : texture BGRA 1280×720 avec BindFlags.RenderTarget.
    public QuadScaler(ID3D11Device device, ID3D11DeviceContext context, ID3D11Texture2D output)
    {
        _device = device;
        _context = context;
        ReadOnlyMemory<byte> vs = Compiler.Compile(ShaderSource, "vs_main", "QuadScaler", "vs_4_0");
        ReadOnlyMemory<byte> ps = Compiler.Compile(ShaderSource, "ps_main", "QuadScaler", "ps_4_0");
        _vertexShader = device.CreateVertexShader(vs.Span);
        _pixelShader = device.CreatePixelShader(ps.Span);
        _sampler = device.CreateSamplerState(new SamplerDescription
        {
            Filter = Filter.MinMagMipLinear,
            AddressU = TextureAddressMode.Clamp,
            AddressV = TextureAddressMode.Clamp,
            AddressW = TextureAddressMode.Clamp,
            MaxLOD = float.MaxValue,
            ComparisonFunc = ComparisonFunction.Never,
        });
        _outputView = device.CreateRenderTargetView(output);
    }

    // Vrai si le GPU sait générer les mipmaps d'une texture BGRA (sinon : repli processeur).
    public static bool IsSupported(ID3D11Device device) =>
        (device.CheckFormatSupport(Format.B8G8R8A8_UNorm) & FormatSupport.MipAutogen) != 0;

    // Dessine la texture source (BGRA) dans la sortie 1280×720.
    public void Scale(ID3D11Texture2D source)
    {
        Texture2DDescription desc = source.Description;
        EnsureMipTexture((int)desc.Width, (int)desc.Height);

        _context.CopySubresourceRegion(_mipTexture!, 0, 0, 0, 0, source, 0);
        _context.GenerateMips(_mipView!);

        _context.ClearRenderTargetView(_outputView, new Color4(0, 0, 0, 1));
        _context.OMSetRenderTargets(_outputView);
        _context.RSSetViewport(new Viewport(_dest.X, _dest.Y, _dest.Width, _dest.Height));
        _context.IASetInputLayout(null);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _context.VSSetShader(_vertexShader);
        _context.PSSetShader(_pixelShader);
        _context.PSSetShaderResource(0, _mipView!);
        _context.PSSetSampler(0, _sampler);
        _context.Draw(3, 0);

        // La texture redevient libre pour la copie suivante.
        _context.PSSetShaderResource(0, null!);
        _context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
    }

    // Texture à chaîne de mipmaps complète, recréée si la taille de la capture change.
    private void EnsureMipTexture(int width, int height)
    {
        if (_mipTexture is not null && width == _width && height == _height)
        {
            return;
        }

        _mipView?.Dispose();
        _mipTexture?.Dispose();
        _mipTexture = _device.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 0,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource,
            MiscFlags = ResourceOptionFlags.GenerateMips,
        });
        _mipView = _device.CreateShaderResourceView(_mipTexture);
        _width = width;
        _height = height;
        _dest = LetterboxCalculator.Compute(width, height);
    }

    public void Dispose()
    {
        _mipView?.Dispose();
        _mipTexture?.Dispose();
        _outputView.Dispose();
        _sampler.Dispose();
        _pixelShader.Dispose();
        _vertexShader.Dispose();
    }
}

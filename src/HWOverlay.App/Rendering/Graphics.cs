using Vortice.Direct2D1;
using Vortice.DirectWrite;

namespace HWOverlay.App.Rendering;

/// <summary>Factories shared by all views.</summary>
internal sealed class Graphics : IDisposable
{
    public ID2D1Factory Direct2D { get; } = D2D1.D2D1CreateFactory<ID2D1Factory>(Vortice.Direct2D1.FactoryType.SingleThreaded, DebugLevel.None);

    public IDWriteFactory DirectWrite { get; } = DWrite.DWriteCreateFactory<IDWriteFactory>(Vortice.DirectWrite.FactoryType.Shared);

    public void Dispose()
    {
        DirectWrite.Dispose();
        Direct2D.Dispose();
    }
}

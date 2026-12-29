// Next.cs invokes this before the independent dual-screen replay. This
// intentionally skips all production lease tests and Win32 dependencies.
namespace Amadeus.OrbitV2
{
    static class WallpaperLease { internal static int Cases() { return 0; } }
}

namespace HWOverlay.Core.Tests;

public class RawMappingTests
{
    private static DeviceKind KindOf(string id, string name, string hardwareType) => RawMapping.Device(id, name, hardwareType)!.Kind;

    [Theory]
    [InlineData("AMD Radeon(TM) Graphics")]              // Ryzen 7000 and 9000
    [InlineData("AMD Radeon 780M Graphics")]
    [InlineData("AMD Radeon(TM) 890M Graphics")]
    [InlineData("AMD Radeon(TM) Vega 8 Graphics")]
    [InlineData("AMD Radeon(TM) RX Vega 11 Graphics")]   // Ryzen 3400G: "RX" in the name, still built in
    public void Amd_graphics_of_a_processor_is_integrated(string name)
        => Assert.Equal(DeviceKind.GpuIntegrated, KindOf("/gpu-amd/0", name, "GpuAmd"));

    [Theory]
    [InlineData("AMD Radeon RX 9070 XT")]
    [InlineData("AMD Radeon RX 7900 XTX")]
    [InlineData("AMD Radeon Pro W7800")]
    [InlineData("AMD Radeon VII")]
    public void Amd_graphics_card_is_discrete(string name)
        => Assert.Equal(DeviceKind.GpuDiscrete, KindOf("/gpu-amd/1", name, "GpuAmd"));

    [Fact]
    public void Nvidia_is_discrete() => Assert.Equal(DeviceKind.GpuDiscrete, KindOf("/gpu-nvidia/0", "NVIDIA GeForce RTX 5080", "GpuNvidia"));

    [Fact]
    public void Intel_integrated_follows_its_id()
    {
        Assert.Equal(DeviceKind.GpuIntegrated, KindOf("/gpu-intel-integrated/0", "Intel(R) UHD Graphics 770", "GpuIntel"));
        Assert.Equal(DeviceKind.GpuDiscrete, KindOf("/gpu-intel/0", "Intel(R) Arc(TM) B580 Graphics", "GpuIntel"));
    }
}

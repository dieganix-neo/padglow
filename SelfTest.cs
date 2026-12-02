using System.Buffers.Binary;

namespace PadGlow;

internal static class SelfTest
{
    public static void Run()
    {
        var colour = new Rgb(0x12, 0x34, 0x56);
        var (hue, saturation, value) = colour.ToHsv();
        Require(Rgb.FromHsv(hue, saturation, value) == colour, "HSV conversion");
        Require(!Rgb.TryParse("#bad", out _), "Invalid hex");
        Require(Lighting.Frame(LightEffect.Fade, colour, 1, 0) == colour, "Fade at full brightness");
        Require(Lighting.Frame(LightEffect.Fade, colour, 1, .5) == default, "Fade at the bottom of the cycle");
        Require(Lighting.Frame(LightEffect.Rainbow, colour, 1, 1.0 / 3) == new Rgb(0, 255, 0), "Rainbow cycle");
        Require(Lighting.Frame(LightEffect.Solid, colour, .5, .7) == new Rgb(9, 26, 43), "Solid brightness");
        Require(Lighting.Frame(LightEffect.Off, colour, 1, 0) == default, "Off");

        var ds = Reports.Build(ControllerKind.DualSense, false, 63, 0, colour);
        Require(ds[0] == 0x02 && ds[2] == 4 && ds[45..48].SequenceEqual(new byte[] { 18, 52, 86 }), "DualSense USB");
        var dsSetup = Reports.Build(ControllerKind.DualSense, false, 48, 0, default, initialise: true);
        Require(dsSetup[39] == 2 && dsSetup[42] == 2, "DualSense lightbar setup");
        var dsBt = Reports.Build(ControllerKind.DualSense, true, 78, 31, colour);
        Require(dsBt[0] == 0x31 && dsBt[1] == 0xF0 && dsBt[2] == 0x10 && dsBt[4] == 4 &&
            dsBt[47..50].SequenceEqual(new byte[] { 18, 52, 86 }) &&
            BinaryPrimitives.ReadUInt32LittleEndian(dsBt.AsSpan(74)) == 0x61A0B67D, "DualSense Bluetooth");

        var ds4 = Reports.Build(ControllerKind.DualShock4, false, 32, 0, colour);
        Require(ds4[0] == 5 && ds4[1] == 6 && ds4[6..9].SequenceEqual(new byte[] { 18, 52, 86 }), "DualShock 4 USB");
        var ds4Bt = Reports.Build(ControllerKind.DualShock4, true, 334, 0, colour);
        Require(ds4Bt[0] == 0x11 && ds4Bt[1] == 0xC0 && ds4Bt[3] == 6 &&
            ds4Bt[8..11].SequenceEqual(new byte[] { 18, 52, 86 }) &&
            BinaryPrimitives.ReadUInt32LittleEndian(ds4Bt.AsSpan(74)) == 0x89F1F2E4 &&
            ds4Bt[78..].All(b => b == 0), "DualShock 4 Bluetooth and Windows padding");

        NativeHid.FindControllers();
    }

    private static void Require(bool passed, string context)
    {
        if (!passed)
            throw new InvalidOperationException(context + " failed.");
    }
}

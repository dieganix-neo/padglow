using System.Buffers.Binary;
using System.Globalization;
using System.Windows.Media;

namespace PadGlow;

internal enum LightEffect { Solid, Rainbow, Fade, Off }
internal enum ControllerKind { DualSense, DualShock4 }

internal readonly record struct Rgb(byte R, byte G, byte B)
{
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";
    public Color Color => Color.FromRgb(R, G, B);

    public static bool TryParse(string text, out Rgb colour)
    {
        var hex = text.Trim().TrimStart('#');
        if (hex.Length == 6 && uint.TryParse(hex, NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture, out var value))
        {
            colour = new((byte)(value >> 16), (byte)(value >> 8), (byte)value);
            return true;
        }

        colour = default;
        return false;
    }

    public Rgb Scale(double amount) => new(
        (byte)Math.Round(R * amount), (byte)Math.Round(G * amount), (byte)Math.Round(B * amount));

    public (double Hue, double Saturation, double Value) ToHsv()
    {
        var high = Math.Max(R, Math.Max(G, B));
        var low = Math.Min(R, Math.Min(G, B));
        var range = high - low;
        var hue = range == 0 ? 0 : high == R ? (G - B) / (double)range
            : high == G ? (B - R) / (double)range + 2 : (R - G) / (double)range + 4;
        return ((hue + 6) % 6 / 6, high == 0 ? 0 : range / (double)high, high / 255.0);
    }

    public static Rgb FromHsv(double hue, double saturation, double value)
    {
        var sector = (hue - Math.Floor(hue)) * 6;
        var chroma = value * saturation;
        var middle = chroma * (1 - Math.Abs(sector % 2 - 1));
        var (r, g, b) = (int)sector switch
        {
            0 => (chroma, middle, 0.0),
            1 => (middle, chroma, 0.0),
            2 => (0.0, chroma, middle),
            3 => (0.0, middle, chroma),
            4 => (middle, 0.0, chroma),
            _ => (chroma, 0.0, middle)
        };
        var match = value - chroma;
        return new((byte)Math.Round((r + match) * 255), (byte)Math.Round((g + match) * 255),
            (byte)Math.Round((b + match) * 255));
    }
}

internal static class Lighting
{
    public static Rgb Frame(LightEffect effect, Rgb colour, double brightness, double phase) => effect switch
    {
        LightEffect.Off => default,
        LightEffect.Fade => colour.Scale(brightness * (0.5 + 0.5 * Math.Cos(2 * Math.PI * phase))),
        LightEffect.Rainbow => Rgb.FromHsv(phase, 1, brightness),
        _ => colour.Scale(brightness)
    };
}

internal static class Reports
{
    public static byte[] Build(ControllerKind kind, bool bluetooth, int length, int sequence,
        Rgb colour, bool initialise = false)
    {
        var report = new byte[length];
        var common = bluetooth ? 3 : 1;
        if (kind == ControllerKind.DualSense)
        {
            report[0] = bluetooth ? (byte)0x31 : (byte)0x02;
            if (bluetooth)
            {
                report[1] = (byte)((sequence & 15) << 4);
                report[2] = 0x10;
            }

            if (initialise)
            {
                report[common + 38] = 0x02;
                report[common + 41] = 0x02;
            }
            else
            {
                report[common + 1] = 0x04;
                WriteColour(report, common + 44, colour);
            }
        }
        else
        {
            report[0] = bluetooth ? (byte)0x11 : (byte)0x05;
            if (bluetooth)
                report[1] = 0xC0;
            report[common] = 0x06; // Enable RGB and clear hardware blinking.
            WriteColour(report, common + 5, colour);
        }

        if (bluetooth)
        {
            const int crcOffset = 74;
            var crc = AppendCrc(uint.MaxValue, 0xA2);
            foreach (var value in report.AsSpan(0, crcOffset))
                crc = AppendCrc(crc, value);
            BinaryPrimitives.WriteUInt32LittleEndian(report.AsSpan(crcOffset), ~crc);
        }

        return report;
    }

    private static void WriteColour(byte[] report, int offset, Rgb colour)
    {
        report[offset] = colour.R;
        report[offset + 1] = colour.G;
        report[offset + 2] = colour.B;
    }

    private static uint AppendCrc(uint crc, byte value)
    {
        crc ^= value;
        for (var bit = 0; bit < 8; bit++)
            crc = (crc >> 1) ^ ((crc & 1) == 1 ? 0xEDB88320u : 0);
        return crc;
    }
}

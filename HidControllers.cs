using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PadGlow;

internal sealed record Controller(string Path, string Name, ControllerKind Kind, bool Bluetooth, int ReportLength)
{
    public string Label => $"{Name}  ·  {(Bluetooth ? "Bluetooth" : "USB")}";
}

internal sealed class HidConnection(Controller controller) : IDisposable
{
    private FileStream? stream;
    private int sequence;
    private long? initialisedAt;
    private bool startupRetry;

    public async Task SendAsync(Rgb colour, bool changed)
    {
        var retrySetup = controller.Bluetooth && !startupRetry && initialisedAt is long start
            && Stopwatch.GetElapsedTime(start).TotalSeconds >= 4;
        if (!changed && !retrySetup)
            return;

        if (stream is null)
        {
            var handle = NativeHid.Open(controller.Path, write: true);
            if (handle.IsInvalid)
            {
                var error = Marshal.GetLastPInvokeError();
                handle.Dispose();
                throw new Win32Exception(error);
            }

            try { stream = new FileStream(handle, FileAccess.Write, bufferSize: 1, isAsync: true); }
            catch { handle.Dispose(); throw; }
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        if (controller.Kind == ControllerKind.DualSense && (initialisedAt is null || retrySetup))
        {
            await WriteAsync(default, initialise: true, timeout.Token);
            startupRetry = retrySetup;
            initialisedAt = Stopwatch.GetTimestamp();
        }
        await WriteAsync(colour, initialise: false, timeout.Token);
    }

    private ValueTask WriteAsync(Rgb colour, bool initialise, CancellationToken cancellation) =>
        stream!.WriteAsync(Reports.Build(controller.Kind, controller.Bluetooth, controller.ReportLength,
            sequence++, colour, initialise), cancellation);

    public void Dispose() => stream?.Dispose();
}

internal static class NativeHid
{
    private const int PresentOnly = 0;
    private const int BufferSmall = 0x1A;
    private const int HidSuccess = 0x00110000;

    public static IReadOnlyList<Controller> FindControllers()
    {
        HidD_GetHidGuid(out var guid);
        var controllers = new List<Controller>();

        // The device list can grow between the size and data requests.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var result = CM_Get_Device_Interface_List_Size(out var length, ref guid, null, PresentOnly);
            if (result != 0)
                throw new IOException($"HID enumeration failed ({result:X}).");

            var buffer = new char[length];
            result = CM_Get_Device_Interface_List(ref guid, null, buffer, length, PresentOnly);
            if (result == BufferSmall)
                continue;
            if (result != 0)
                throw new IOException($"HID enumeration failed ({result:X}).");

            foreach (var path in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                var controller = Identify(path);
                if (controller is not null)
                    controllers.Add(controller);
            }
            return controllers;
        }

        throw new IOException("The HID device list changed during the scan.");
    }

    private static Controller? Identify(string path)
    {
        using var handle = Open(path);
        if (handle.IsInvalid)
            return null;

        var attributes = new Attributes { Size = Marshal.SizeOf<Attributes>() };
        if (!HidD_GetAttributes(handle, ref attributes) || attributes.Vendor != 0x054C)
            return null;

        var name = attributes.Product switch
        {
            0x0CE6 => "DualSense",
            0x0DF2 => "DualSense Edge",
            0x05C4 or 0x09CC => "DualShock 4",
            _ => null
        };
        if (name is null || !HidD_GetPreparsedData(handle, out var descriptor))
            return null;

        try
        {
            if (HidP_GetCaps(descriptor, out var caps) != HidSuccess || caps.UsagePage != 1 ||
                caps.Usage is not (4 or 5))
                return null;

            var kind = attributes.Product is 0x05C4 or 0x09CC ? ControllerKind.DualShock4 : ControllerKind.DualSense;
            var minimumLength = kind == ControllerKind.DualSense ? 48 : 32;
            if (caps.OutputLength < minimumLength)
                return null;

            return new Controller(path, name, kind, caps.OutputLength >= 78, caps.OutputLength);
        }
        finally { HidD_FreePreparsedData(descriptor); }
    }

    public static SafeFileHandle Open(string path, bool write = false) =>
        CreateFile(path, write ? 0x40000000u : 0, 3, IntPtr.Zero, 3,
            write ? 0x40000000u : 0, IntPtr.Zero);

    [StructLayout(LayoutKind.Sequential)]
    private struct Attributes
    {
        public int Size;
        public ushort Vendor, Product, Version;
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct Caps
    {
        [FieldOffset(0)] public ushort Usage;
        [FieldOffset(2)] public ushort UsagePage;
        [FieldOffset(6)] public ushort OutputLength;
    }

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_List_SizeW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List_Size(out int length, ref Guid classGuid,
        string? deviceId, int flags);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_ListW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List(ref Guid classGuid, string? deviceId,
        [Out] char[] buffer, int length, int flags);

    [DllImport("hid.dll")]
    private static extern void HidD_GetHidGuid(out Guid guid);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetAttributes(SafeFileHandle handle, ref Attributes attributes);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr descriptor);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(IntPtr descriptor);

    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(IntPtr descriptor, out Caps caps);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share,
        IntPtr security, uint creation, uint flags, IntPtr template);
}
